using System.Net;
using System.Text;

using Microsoft.EntityFrameworkCore;

using Newtonsoft.Json;

using XtremeIdiots.Portal.Repository.Abstractions.Constants.V1;
using XtremeIdiots.Portal.Repository.Abstractions.Models.V1.MapRotations;
using XtremeIdiots.Portal.Repository.DataLib;

namespace XtremeIdiots.Portal.Repository.Api.IntegrationTests.V1;

[Trait("Category", "Integration")]
public class MapRotationsTests : IClassFixture<CustomWebApplicationFactory>, IAsyncLifetime
{
    [Theory]
    [InlineData(GameType.CallOfDuty4, GameType.CallOfDuty4x)]
    [InlineData(GameType.CallOfDuty4x, GameType.CallOfDuty4)]
    public async Task AssignCompatibleRotation_ThroughHttpPublishesWithoutApplyingToServer(
        GameType rotationType, GameType serverType)
    {
        var rotationId = Guid.NewGuid();
        var serverId = Guid.NewGuid();
        _factory.SeedDatabase(ctx =>
        {
            ctx.MapRotations.Add(new MapRotation
            {
                MapRotationId = rotationId,
                Title = "Compatible rotation",
                GameType = (int)rotationType,
                GameMode = "war",
                Version = 1
            });
            ctx.GameServers.Add(new GameServer
            {
                GameServerId = serverId,
                Title = "Compatible server",
                GameType = (int)serverType,
                Hostname = "127.0.0.1",
                QueryPort = 28960
            });
            ctx.SaveChanges();
        });
        var request = new CreateMapRotationServerAssignmentDto(rotationId, serverId)
        {
            ConfigFilePath = "server.cfg",
            ConfigVariableName = "sv_maprotation"
        };

        var response = await _client.PostAsync("/v1.0/map-rotations/assignments",
            new StringContent(JsonConvert.SerializeObject(request), Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var rotationResponse = await _client.GetAsync($"/v1.0/map-rotations/{rotationId}");
        var saved = JsonConvert.DeserializeObject<MX.Api.Abstractions.ApiResponse<MapRotationDto>>(
            await rotationResponse.Content.ReadAsStringAsync())!.Data!;
        Assert.Equal(MapRotationStatus.Published, saved.Status);
        var assignment = Assert.Single(saved.ServerAssignments!);
        Assert.Equal(DeploymentState.Pending, assignment.DeploymentState);
        Assert.Equal(ActivationState.Inactive, assignment.ActivationState);
        Assert.Null(assignment.ActivatedVersion);
        Assert.Equal(rotationType, saved.GameType);
    }

    private readonly CustomWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public MapRotationsTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = _factory.CreateClient();
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync()
    {
        _client.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Observation_RequiresExplicitEntries_AndSupportsEmptyPrivateServerRotation()
    {
        var serverId = Guid.NewGuid();
        _factory.SeedDatabase(ctx =>
        {
            ctx.GameServers.Add(new() { GameServerId = serverId, GameType = 2, Title = "Private", Hostname = "localhost", ServerListEnabled = false });
            ctx.SaveChanges();
        });
        var missingEntries = await _client.PutAsync($"/v1.0/map-rotations/servers/{serverId}/observed",
            new StringContent(JsonConvert.SerializeObject(new { ObservedAt = DateTimeOffset.UtcNow }), Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, missingEntries.StatusCode);
        var response = await _client.PutAsync($"/v1.0/map-rotations/servers/{serverId}/observed",
            new StringContent(JsonConvert.SerializeObject(new ObserveServerRotationDto
            {
                ObservedAt = DateTimeOffset.UtcNow,
                Entries = []
            }), Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var effective = await _client.GetAsync($"/v1.0/map-rotations/servers/{serverId}/effective");
        Assert.Equal(HttpStatusCode.OK, effective.StatusCode);
        var result = JsonConvert.DeserializeObject<MX.Api.Abstractions.ApiResponse<PublicServerRotationDto>>(
            await effective.Content.ReadAsStringAsync())!.Data!;
        Assert.False(result.IsAvailable);
        Assert.Empty(result.Maps);
        Assert.Null(result.Source);
    }

    [Fact]
    public async Task ManagedVariant_IsAvailableThroughBothHttpReadsWithoutBecomingEffective()
    {
        var serverId = Guid.NewGuid();
        var assignmentId = Guid.NewGuid();
        var now = DateTime.UtcNow;
        _factory.SeedDatabase(ctx =>
        {
            var server = new GameServer
            {
                GameServerId = serverId,
                GameType = (int)GameType.CallOfDuty5,
                Title = "Variants",
                Hostname = "localhost",
                ServerListEnabled = true
            };
            var map = new Map { MapId = Guid.NewGuid(), GameType = (int)GameType.CallOfDuty5, MapName = "mp_variant" };
            var rotation = new MapRotation
            {
                MapRotationId = Guid.NewGuid(),
                GameType = (int)GameType.CallOfDuty5,
                Title = "Small",
                GameMode = "war",
                Version = 1,
                CreatedAt = now,
                UpdatedAt = now,
                MapRotationMaps = [new() { MapRotationMapId = Guid.NewGuid(), Map = map, SortOrder = 0, GameMode = "dm" }]
            };
            ctx.MapRotationServerAssignments.Add(new()
            {
                MapRotationServerAssignmentId = assignmentId,
                GameServer = server,
                MapRotation = rotation,
                ConfigVariableName = "scr_small_rotation",
                DeploymentState = (int)DeploymentState.Synced,
                ActivationState = (int)ActivationState.Active,
                DeployedVersion = 1,
                ActivatedVersion = 1,
                CreatedAt = now,
                UpdatedAt = now
            });
            ctx.SaveChanges();
        });
        var publicResponse = await _client.GetAsync("/v1.0/map-rotations/public-servers");
        var effectiveResponse = await _client.GetAsync($"/v1.0/map-rotations/servers/{serverId}/effective");

        Assert.Equal(HttpStatusCode.OK, publicResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, effectiveResponse.StatusCode);
        var publicPayload = JsonConvert.DeserializeObject<MX.Api.Abstractions.ApiResponse<PublicServerRotationsDto>>(
            await publicResponse.Content.ReadAsStringAsync())!.Data!;
        var effective = JsonConvert.DeserializeObject<MX.Api.Abstractions.ApiResponse<PublicServerRotationDto>>(
            await effectiveResponse.Content.ReadAsStringAsync())!.Data!;
        var listed = Assert.Single(publicPayload.Servers, s => s.GameServerId == serverId);
        Assert.False(listed.IsAvailable);
        Assert.Empty(listed.Maps);
        Assert.Equal(assignmentId, Assert.Single(listed.ManagedVariants).MapRotationServerAssignmentId);
        Assert.Equal("dm", Assert.Single(Assert.Single(effective.ManagedVariants).Maps).GameMode);
        Assert.Empty(JsonConvert.DeserializeObject<PublicServerRotationDto>("{}")!.ManagedVariants);
    }

    [Fact]
    public async Task GetMapRotations_ReturnsOk()
    {
        var rotationId = Guid.NewGuid();
        _factory.SeedDatabase(ctx =>
        {
            ctx.MapRotations.Add(new MapRotation
            {
                MapRotationId = rotationId,
                GameType = (int)GameType.CallOfDuty4,
                Title = "Test Rotation",
                GameMode = "dm",
                Version = 1,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });
            ctx.SaveChanges();
        });

        var response = await _client.GetAsync("/v1.0/map-rotations");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        Assert.Contains("Test Rotation", content);
    }

    [Fact]
    public async Task GetPublicServerRotations_ReturnsGlobalAndServerPopularity()
    {
        var serverId = Guid.NewGuid();
        var mapId = Guid.NewGuid();
        var playerId = Guid.NewGuid();
        var now = DateTime.UtcNow;
        _factory.SeedDatabase(ctx =>
        {
            var server = new GameServer
            {
                GameServerId = serverId,
                GameType = (int)GameType.CallOfDuty5,
                Title = "Public server popularity",
                Hostname = "127.0.0.1",
                ServerListEnabled = true
            };
            var map = new Map
            {
                MapId = mapId,
                GameType = (int)GameType.CallOfDuty5,
                MapName = "mp_popularity",
                TotalLikes = 9,
                TotalDislikes = 3
            };
            ctx.AddRange(server, map,
                new Player { PlayerId = playerId, GameType = (int)GameType.CallOfDuty5, FirstSeen = now, LastSeen = now },
                new GameServerStat
                {
                    GameServerStatId = Guid.NewGuid(),
                    GameServerId = serverId,
                    MapName = map.MapName,
                    Timestamp = now,
                    PlayerCount = 1
                },
                new MapVote
                {
                    MapVoteId = Guid.NewGuid(),
                    GameServerId = serverId,
                    MapId = mapId,
                    PlayerId = playerId,
                    Like = true,
                    Timestamp = now
                });
            ctx.SaveChanges();
        });

        var observationResponse = await _client.PutAsync($"/v1.0/map-rotations/servers/{serverId}/observed",
            new StringContent(JsonConvert.SerializeObject(new ObserveServerRotationDto
            {
                ObservedAt = DateTimeOffset.UtcNow,
                Entries = [new() { MapName = "mp_popularity", GameMode = "dm" }]
            }), Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, observationResponse.StatusCode);
        var response = await _client.GetAsync("/v1.0/map-rotations/public-servers");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = JsonConvert.DeserializeObject<MX.Api.Abstractions.ApiResponse<PublicServerRotationsDto>>(
            await response.Content.ReadAsStringAsync())!.Data!;
        var server = Assert.Single(payload.Servers, item => item.GameServerId == serverId);
        var map = Assert.Single(server.Maps);
        Assert.False(server.IsObservedHistory);
        Assert.True(server.IsAvailable);
        Assert.Equal(RotationSource.ServerObserved, server.Source);
        Assert.Equal("dm", map.GameMode);
        Assert.Equal((9, 3, 12, 75d), (map.Likes, map.Dislikes, map.Votes, map.Approval));
        Assert.Equal((1, 0, 1, 100d), (map.ServerLikes, map.ServerDislikes, map.ServerVotes, map.ServerApproval));
    }

    [Fact]
    public async Task GetMapRotation_ReturnsOk_WhenExists()
    {
        var rotationId = Guid.NewGuid();
        _factory.SeedDatabase(ctx =>
        {
            ctx.MapRotations.Add(new MapRotation
            {
                MapRotationId = rotationId,
                GameType = (int)GameType.CallOfDuty5,
                Title = "Sniper Rotation",
                GameMode = "tdm",
                Version = 1,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });
            ctx.SaveChanges();
        });

        var response = await _client.GetAsync($"/v1.0/map-rotations/{rotationId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        Assert.Contains("Sniper Rotation", content);
    }

    [Fact]
    public async Task GetMapRotation_ReturnsNotFound_WhenMissing()
    {
        var response = await _client.GetAsync($"/v1.0/map-rotations/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task CreateMapRotation_ReturnsCreated()
    {
        var mapId = Guid.NewGuid();
        _factory.SeedDatabase(ctx =>
        {
            ctx.Maps.Add(new Map
            {
                MapId = mapId,
                GameType = (int)GameType.CallOfDuty4,
                MapName = "mp_crash"
            });
            ctx.SaveChanges();
        });

        var dto = new CreateMapRotationDto(GameType.CallOfDuty4, "DM Small Rotation", "dm")
        {
            Description = "Small maps for DM",
            MapIds = [mapId]
        };

        var json = JsonConvert.SerializeObject(dto);
        var content = new StringContent(json, Encoding.UTF8, "application/json");

        var response = await _client.PostAsync("/v1.0/map-rotations", content);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var responseContent = await response.Content.ReadAsStringAsync();
        Assert.Contains("DM Small Rotation", responseContent);
    }

    [Fact]
    public async Task UpdateMapRotation_ReturnsOk()
    {
        var rotationId = Guid.NewGuid();
        _factory.SeedDatabase(ctx =>
        {
            ctx.MapRotations.Add(new MapRotation
            {
                MapRotationId = rotationId,
                GameType = (int)GameType.CallOfDuty4,
                Title = "Original Title",
                GameMode = "dm",
                Version = 1,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });
            ctx.SaveChanges();
        });

        var dto = new UpdateMapRotationDto(rotationId) { Title = "Updated Title" };
        var json = JsonConvert.SerializeObject(dto);
        var content = new StringContent(json, Encoding.UTF8, "application/json");

        var request = new HttpRequestMessage(HttpMethod.Patch, $"/v1.0/map-rotations/{rotationId}")
        {
            Content = content
        };

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task DeleteMapRotation_ReturnsOk()
    {
        var rotationId = Guid.NewGuid();
        _factory.SeedDatabase(ctx =>
        {
            ctx.MapRotations.Add(new MapRotation
            {
                MapRotationId = rotationId,
                GameType = (int)GameType.CallOfDuty4,
                Title = "To Delete",
                GameMode = "dm",
                Version = 1,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });
            ctx.SaveChanges();
        });

        var response = await _client.DeleteAsync($"/v1.0/map-rotations/{rotationId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        // Verify it's gone
        var getResponse = await _client.GetAsync($"/v1.0/map-rotations/{rotationId}");
        Assert.Equal(HttpStatusCode.NotFound, getResponse.StatusCode);
    }

    [Fact]
    public async Task CreateServerAssignment_ReturnsCreated()
    {
        var rotationId = Guid.NewGuid();
        var serverId = Guid.NewGuid();
        _factory.SeedDatabase(ctx =>
        {
            ctx.MapRotations.Add(new MapRotation
            {
                MapRotationId = rotationId,
                GameType = (int)GameType.CallOfDuty4,
                Title = "DM Rotation",
                GameMode = "dm",
                Version = 1,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });
            ctx.GameServers.Add(new GameServer
            {
                GameServerId = serverId,
                Title = "DM Server",
                GameType = (int)GameType.CallOfDuty4,
                Hostname = "127.0.0.1",
                QueryPort = 28960
            });
            ctx.SaveChanges();
        });

        var dto = new CreateMapRotationServerAssignmentDto(rotationId, serverId)
        {
            ConfigFilePath = "server.cfg",
            ConfigVariableName = "sv_maprotation"
        };

        var json = JsonConvert.SerializeObject(dto);
        var content = new StringContent(json, Encoding.UTF8, "application/json");

        var response = await _client.PostAsync("/v1.0/map-rotations/assignments", content);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task CreateServerAssignment_ReturnsBadRequest_WhenGameTypeMismatch()
    {
        var rotationId = Guid.NewGuid();
        var serverId = Guid.NewGuid();
        _factory.SeedDatabase(ctx =>
        {
            ctx.MapRotations.Add(new MapRotation
            {
                MapRotationId = rotationId,
                GameType = (int)GameType.CallOfDuty4,
                Title = "COD4 Rotation",
                GameMode = "dm",
                Version = 1,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });
            ctx.GameServers.Add(new GameServer
            {
                GameServerId = serverId,
                Title = "COD5 Server",
                GameType = (int)GameType.CallOfDuty5,
                Hostname = "127.0.0.1",
                QueryPort = 28960
            });
            ctx.SaveChanges();
        });

        var dto = new CreateMapRotationServerAssignmentDto(rotationId, serverId);

        var json = JsonConvert.SerializeObject(dto);
        var content = new StringContent(json, Encoding.UTF8, "application/json");

        var response = await _client.PostAsync("/v1.0/map-rotations/assignments", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task CreateServerAssignment_ReturnsCreated_WhenExistingAssignmentIsRemoving()
    {
        var rotationId = Guid.NewGuid();
        var serverId = Guid.NewGuid();
        var existingAssignmentId = Guid.NewGuid();

        _factory.SeedDatabase(ctx =>
        {
            ctx.MapRotations.Add(new MapRotation
            {
                MapRotationId = rotationId,
                GameType = (int)GameType.CallOfDuty4,
                Title = "DM Rotation",
                GameMode = "dm",
                Version = 1,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });

            ctx.GameServers.Add(new GameServer
            {
                GameServerId = serverId,
                Title = "DM Server",
                GameType = (int)GameType.CallOfDuty4,
                Hostname = "127.0.0.1",
                QueryPort = 28960
            });

            ctx.MapRotationServerAssignments.Add(new MapRotationServerAssignment
            {
                MapRotationServerAssignmentId = existingAssignmentId,
                MapRotationId = rotationId,
                GameServerId = serverId,
                ConfigFilePath = "server.cfg",
                ConfigVariableName = "sv_maprotation",
                DeploymentState = (int)DeploymentState.Removing,
                ActivationState = (int)ActivationState.Inactive,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });

            ctx.SaveChanges();
        });

        var dto = new CreateMapRotationServerAssignmentDto(rotationId, serverId)
        {
            ConfigFilePath = "server.cfg",
            ConfigVariableName = "sv_maprotation"
        };

        var json = JsonConvert.SerializeObject(dto);
        var content = new StringContent(json, Encoding.UTF8, "application/json");

        var response = await _client.PostAsync("/v1.0/map-rotations/assignments", content);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task CreateServerAssignment_ReturnsCreated_WhenDifferentRotationUsesSameTarget()
    {
        var rotationIdA = Guid.NewGuid();
        var rotationIdB = Guid.NewGuid();
        var serverId = Guid.NewGuid();
        var existingAssignmentId = Guid.NewGuid();

        _factory.SeedDatabase(ctx =>
        {
            ctx.MapRotations.AddRange(
                new MapRotation
                {
                    MapRotationId = rotationIdA,
                    GameType = (int)GameType.CallOfDuty4,
                    Title = "Rotation A",
                    GameMode = "dm",
                    Version = 1,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                },
                new MapRotation
                {
                    MapRotationId = rotationIdB,
                    GameType = (int)GameType.CallOfDuty4,
                    Title = "Rotation B",
                    GameMode = "dm",
                    Version = 1,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                });

            ctx.GameServers.Add(new GameServer
            {
                GameServerId = serverId,
                Title = "DM Server",
                GameType = (int)GameType.CallOfDuty4,
                Hostname = "127.0.0.1",
                QueryPort = 28960
            });

            ctx.MapRotationServerAssignments.Add(new MapRotationServerAssignment
            {
                MapRotationServerAssignmentId = existingAssignmentId,
                MapRotationId = rotationIdA,
                GameServerId = serverId,
                ConfigFilePath = "server.cfg",
                ConfigVariableName = "sv_maprotation",
                DeploymentState = (int)DeploymentState.Synced,
                ActivationState = (int)ActivationState.Active,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });

            ctx.SaveChanges();
        });

        var dto = new CreateMapRotationServerAssignmentDto(rotationIdB, serverId)
        {
            ConfigFilePath = "server.cfg",
            ConfigVariableName = "sv_maprotation"
        };

        var json = JsonConvert.SerializeObject(dto);
        var content = new StringContent(json, Encoding.UTF8, "application/json");

        var response = await _client.PostAsync("/v1.0/map-rotations/assignments", content);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task CreateServerAssignment_ReturnsBadRequest_WhenExactDuplicateExists()
    {
        var rotationId = Guid.NewGuid();
        var serverId = Guid.NewGuid();
        var existingAssignmentId = Guid.NewGuid();

        _factory.SeedDatabase(ctx =>
        {
            ctx.MapRotations.Add(new MapRotation
            {
                MapRotationId = rotationId,
                GameType = (int)GameType.CallOfDuty4,
                Title = "Rotation",
                GameMode = "dm",
                Version = 1,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });

            ctx.GameServers.Add(new GameServer
            {
                GameServerId = serverId,
                Title = "DM Server",
                GameType = (int)GameType.CallOfDuty4,
                Hostname = "127.0.0.1",
                QueryPort = 28960
            });

            ctx.MapRotationServerAssignments.Add(new MapRotationServerAssignment
            {
                MapRotationServerAssignmentId = existingAssignmentId,
                MapRotationId = rotationId,
                GameServerId = serverId,
                ConfigFilePath = "server.cfg",
                ConfigVariableName = "sv_maprotation",
                DeploymentState = (int)DeploymentState.Synced,
                ActivationState = (int)ActivationState.Inactive,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });

            ctx.SaveChanges();
        });

        var dto = new CreateMapRotationServerAssignmentDto(rotationId, serverId)
        {
            ConfigFilePath = "server.cfg",
            ConfigVariableName = "sv_maprotation"
        };

        var json = JsonConvert.SerializeObject(dto);
        var content = new StringContent(json, Encoding.UTF8, "application/json");

        var response = await _client.PostAsync("/v1.0/map-rotations/assignments", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("DUPLICATE_CONFIG_TARGET", body);
    }

    [Fact]
    public async Task UpdateServerAssignment_ReturnsBadRequest_WhenUpdateCreatesExactDuplicate()
    {
        var rotationId = Guid.NewGuid();
        var serverId = Guid.NewGuid();
        var assignmentIdA = Guid.NewGuid();
        var assignmentIdB = Guid.NewGuid();

        _factory.SeedDatabase(ctx =>
        {
            ctx.MapRotations.Add(new MapRotation
            {
                MapRotationId = rotationId,
                GameType = (int)GameType.CallOfDuty4,
                Title = "Rotation",
                GameMode = "dm",
                Version = 1,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });

            ctx.GameServers.Add(new GameServer
            {
                GameServerId = serverId,
                Title = "DM Server",
                GameType = (int)GameType.CallOfDuty4,
                Hostname = "127.0.0.1",
                QueryPort = 28960
            });

            ctx.MapRotationServerAssignments.AddRange(
                new MapRotationServerAssignment
                {
                    MapRotationServerAssignmentId = assignmentIdA,
                    MapRotationId = rotationId,
                    GameServerId = serverId,
                    ConfigFilePath = "server.cfg",
                    ConfigVariableName = "sv_maprotation",
                    DeploymentState = (int)DeploymentState.Synced,
                    ActivationState = (int)ActivationState.Active,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                },
                new MapRotationServerAssignment
                {
                    MapRotationServerAssignmentId = assignmentIdB,
                    MapRotationId = rotationId,
                    GameServerId = serverId,
                    ConfigFilePath = "server-alt.cfg",
                    ConfigVariableName = "sv_maprotation_alt",
                    DeploymentState = (int)DeploymentState.Synced,
                    ActivationState = (int)ActivationState.Inactive,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                });

            ctx.SaveChanges();
        });

        var dto = new UpdateMapRotationServerAssignmentDto(assignmentIdB)
        {
            ConfigFilePath = "server.cfg",
            ConfigVariableName = "sv_maprotation"
        };

        var json = JsonConvert.SerializeObject(dto);
        var content = new StringContent(json, Encoding.UTF8, "application/json");
        var request = new HttpRequestMessage(HttpMethod.Patch, $"/v1.0/map-rotations/assignments/{assignmentIdB}")
        {
            Content = content
        };

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PortalDbContext>();
        var assignmentB = await db.MapRotationServerAssignments.FirstAsync(a => a.MapRotationServerAssignmentId == assignmentIdB);

        Assert.Equal("server-alt.cfg", assignmentB.ConfigFilePath);
        Assert.Equal("sv_maprotation_alt", assignmentB.ConfigVariableName);
    }

    [Fact]
    public async Task UpdateServerAssignment_SetActive_DeactivatesOtherActiveAssignmentsOnSameTarget()
    {
        var rotationIdA = Guid.NewGuid();
        var rotationIdB = Guid.NewGuid();
        var serverId = Guid.NewGuid();
        var assignmentIdA = Guid.NewGuid();
        var assignmentIdB = Guid.NewGuid();

        _factory.SeedDatabase(ctx =>
        {
            ctx.MapRotations.AddRange(
                new MapRotation
                {
                    MapRotationId = rotationIdA,
                    GameType = (int)GameType.CallOfDuty4,
                    Title = "Rotation A",
                    GameMode = "dm",
                    Version = 1,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                },
                new MapRotation
                {
                    MapRotationId = rotationIdB,
                    GameType = (int)GameType.CallOfDuty4,
                    Title = "Rotation B",
                    GameMode = "dm",
                    Version = 1,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                });

            ctx.GameServers.Add(new GameServer
            {
                GameServerId = serverId,
                Title = "DM Server",
                GameType = (int)GameType.CallOfDuty4,
                Hostname = "127.0.0.1",
                QueryPort = 28960
            });

            ctx.MapRotationServerAssignments.AddRange(
                new MapRotationServerAssignment
                {
                    MapRotationServerAssignmentId = assignmentIdA,
                    MapRotationId = rotationIdA,
                    GameServerId = serverId,
                    ConfigFilePath = "server.cfg",
                    ConfigVariableName = "sv_maprotation",
                    DeploymentState = (int)DeploymentState.Synced,
                    ActivationState = (int)ActivationState.Active,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                },
                new MapRotationServerAssignment
                {
                    MapRotationServerAssignmentId = assignmentIdB,
                    MapRotationId = rotationIdB,
                    GameServerId = serverId,
                    ConfigFilePath = "server.cfg",
                    ConfigVariableName = "sv_maprotation",
                    DeploymentState = (int)DeploymentState.Synced,
                    ActivationState = (int)ActivationState.Inactive,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                });

            ctx.SaveChanges();
        });

        var dto = new UpdateMapRotationServerAssignmentDto(assignmentIdB)
        {
            ActivationState = ActivationState.Active,
            DeployedVersion = 1,
            ActivatedVersion = 1
        };

        var json = JsonConvert.SerializeObject(dto);
        var content = new StringContent(json, Encoding.UTF8, "application/json");
        var request = new HttpRequestMessage(HttpMethod.Patch, $"/v1.0/map-rotations/assignments/{assignmentIdB}")
        {
            Content = content
        };

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PortalDbContext>();
        var assignmentA = await db.MapRotationServerAssignments.FirstAsync(a => a.MapRotationServerAssignmentId == assignmentIdA);
        var assignmentB = await db.MapRotationServerAssignments.FirstAsync(a => a.MapRotationServerAssignmentId == assignmentIdB);

        Assert.Equal((int)ActivationState.Inactive, assignmentA.ActivationState);
        Assert.Equal((int)ActivationState.Active, assignmentB.ActivationState);
    }

    [Fact]
    public async Task UpdateServerAssignment_WhenTargetChangesAndSetActive_RejectsUnconfirmedTarget()
    {
        var rotationIdA = Guid.NewGuid();
        var rotationIdB = Guid.NewGuid();
        var serverId = Guid.NewGuid();
        var assignmentIdA = Guid.NewGuid();
        var assignmentIdB = Guid.NewGuid();

        _factory.SeedDatabase(ctx =>
        {
            ctx.MapRotations.AddRange(
                new MapRotation
                {
                    MapRotationId = rotationIdA,
                    GameType = (int)GameType.CallOfDuty4,
                    Title = "Rotation A",
                    GameMode = "dm",
                    Version = 1,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                },
                new MapRotation
                {
                    MapRotationId = rotationIdB,
                    GameType = (int)GameType.CallOfDuty4,
                    Title = "Rotation B",
                    GameMode = "dm",
                    Version = 1,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                });

            ctx.GameServers.Add(new GameServer
            {
                GameServerId = serverId,
                Title = "DM Server",
                GameType = (int)GameType.CallOfDuty4,
                Hostname = "127.0.0.1",
                QueryPort = 28960
            });

            ctx.MapRotationServerAssignments.AddRange(
                new MapRotationServerAssignment
                {
                    MapRotationServerAssignmentId = assignmentIdA,
                    MapRotationId = rotationIdA,
                    GameServerId = serverId,
                    ConfigFilePath = "server.cfg",
                    ConfigVariableName = "sv_maprotation",
                    DeploymentState = (int)DeploymentState.Synced,
                    ActivationState = (int)ActivationState.Active,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                },
                new MapRotationServerAssignment
                {
                    MapRotationServerAssignmentId = assignmentIdB,
                    MapRotationId = rotationIdB,
                    GameServerId = serverId,
                    ConfigFilePath = "server-alt.cfg",
                    ConfigVariableName = "sv_maprotation_alt",
                    DeploymentState = (int)DeploymentState.Synced,
                    ActivationState = (int)ActivationState.Inactive,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                });

            ctx.SaveChanges();
        });

        var dto = new UpdateMapRotationServerAssignmentDto(assignmentIdB)
        {
            ConfigFilePath = "server.cfg",
            ConfigVariableName = "sv_maprotation",
            ActivationState = ActivationState.Active
        };

        var json = JsonConvert.SerializeObject(dto);
        var content = new StringContent(json, Encoding.UTF8, "application/json");
        var request = new HttpRequestMessage(HttpMethod.Patch, $"/v1.0/map-rotations/assignments/{assignmentIdB}")
        {
            Content = content
        };

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PortalDbContext>();
        var assignmentA = await db.MapRotationServerAssignments.FirstAsync(a => a.MapRotationServerAssignmentId == assignmentIdA);
        var assignmentB = await db.MapRotationServerAssignments.FirstAsync(a => a.MapRotationServerAssignmentId == assignmentIdB);

        Assert.Equal((int)ActivationState.Active, assignmentA.ActivationState);
        Assert.Equal((int)ActivationState.Inactive, assignmentB.ActivationState);
        Assert.Equal("server-alt.cfg", assignmentB.ConfigFilePath);
        Assert.Equal("sv_maprotation_alt", assignmentB.ConfigVariableName);
    }

    [Fact]
    public async Task UpdateServerAssignment_ReturnsBadRequest_WhenAssignmentIsRemovedAndSetActive()
    {
        var rotationId = Guid.NewGuid();
        var serverId = Guid.NewGuid();
        var assignmentId = Guid.NewGuid();

        _factory.SeedDatabase(ctx =>
        {
            ctx.MapRotations.Add(new MapRotation
            {
                MapRotationId = rotationId,
                GameType = (int)GameType.CallOfDuty4,
                Title = "Rotation",
                GameMode = "dm",
                Version = 1,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });

            ctx.GameServers.Add(new GameServer
            {
                GameServerId = serverId,
                Title = "Server",
                GameType = (int)GameType.CallOfDuty4,
                Hostname = "127.0.0.1",
                QueryPort = 28960
            });

            ctx.MapRotationServerAssignments.Add(new MapRotationServerAssignment
            {
                MapRotationServerAssignmentId = assignmentId,
                MapRotationId = rotationId,
                GameServerId = serverId,
                ConfigFilePath = "server.cfg",
                ConfigVariableName = "sv_maprotation",
                DeploymentState = (int)DeploymentState.Removed,
                ActivationState = (int)ActivationState.Inactive,
                UnassignedAt = DateTime.UtcNow.AddHours(-1),
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });

            ctx.SaveChanges();
        });

        var dto = new UpdateMapRotationServerAssignmentDto(assignmentId)
        {
            ActivationState = ActivationState.Active
        };

        var json = JsonConvert.SerializeObject(dto);
        var content = new StringContent(json, Encoding.UTF8, "application/json");
        var request = new HttpRequestMessage(HttpMethod.Patch, $"/v1.0/map-rotations/assignments/{assignmentId}")
        {
            Content = content
        };

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PortalDbContext>();
        var assignment = await db.MapRotationServerAssignments.FindAsync(assignmentId);
        Assert.Equal((int)DeploymentState.Removed, assignment!.DeploymentState);
        Assert.Equal((int)ActivationState.Inactive, assignment.ActivationState);
    }

    [Fact]
    public async Task DeleteServerAssignment_ReturnsBadRequest_WhenRemovedAssignmentIsWithinRetentionWindow()
    {
        var rotationId = Guid.NewGuid();
        var serverId = Guid.NewGuid();
        var assignmentId = Guid.NewGuid();

        _factory.SeedDatabase(ctx =>
        {
            ctx.MapRotations.Add(new MapRotation
            {
                MapRotationId = rotationId,
                GameType = (int)GameType.CallOfDuty4,
                Title = "Rotation",
                GameMode = "dm",
                Version = 1,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });

            ctx.GameServers.Add(new GameServer
            {
                GameServerId = serverId,
                Title = "Server",
                GameType = (int)GameType.CallOfDuty4,
                Hostname = "127.0.0.1",
                QueryPort = 28960
            });

            ctx.MapRotationServerAssignments.Add(new MapRotationServerAssignment
            {
                MapRotationServerAssignmentId = assignmentId,
                MapRotationId = rotationId,
                GameServerId = serverId,
                DeploymentState = (int)DeploymentState.Removed,
                ActivationState = (int)ActivationState.Inactive,
                UnassignedAt = DateTime.UtcNow.AddHours(-2),
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });

            ctx.SaveChanges();
        });

        var response = await _client.DeleteAsync($"/v1.0/map-rotations/assignments/{assignmentId}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PortalDbContext>();
        Assert.NotNull(await db.MapRotationServerAssignments.FindAsync(assignmentId));
    }

    [Fact]
    public async Task DeleteServerAssignment_ReturnsBadRequest_WhenRemovedAssignmentHasNullUnassignedAtWithinRetentionWindow()
    {
        var rotationId = Guid.NewGuid();
        var serverId = Guid.NewGuid();
        var assignmentId = Guid.NewGuid();

        _factory.SeedDatabase(ctx =>
        {
            ctx.MapRotations.Add(new MapRotation
            {
                MapRotationId = rotationId,
                GameType = (int)GameType.CallOfDuty4,
                Title = "Rotation",
                GameMode = "dm",
                Version = 1,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });

            ctx.GameServers.Add(new GameServer
            {
                GameServerId = serverId,
                Title = "Server",
                GameType = (int)GameType.CallOfDuty4,
                Hostname = "127.0.0.1",
                QueryPort = 28960
            });

            ctx.MapRotationServerAssignments.Add(new MapRotationServerAssignment
            {
                MapRotationServerAssignmentId = assignmentId,
                MapRotationId = rotationId,
                GameServerId = serverId,
                DeploymentState = (int)DeploymentState.Removed,
                ActivationState = (int)ActivationState.Inactive,
                UnassignedAt = null,
                CreatedAt = DateTime.UtcNow.AddHours(-2),
                UpdatedAt = DateTime.UtcNow.AddHours(-2)
            });

            ctx.SaveChanges();
        });

        var response = await _client.DeleteAsync($"/v1.0/map-rotations/assignments/{assignmentId}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PortalDbContext>();
        Assert.NotNull(await db.MapRotationServerAssignments.FindAsync(assignmentId));
    }

    [Fact]
    public async Task DeleteServerAssignment_RemovesAssignmentAndOperations_WhenRemovedAssignmentIsPastRetentionWindow()
    {
        var rotationId = Guid.NewGuid();
        var serverId = Guid.NewGuid();
        var assignmentId = Guid.NewGuid();
        var operationId = Guid.NewGuid();

        _factory.SeedDatabase(ctx =>
        {
            ctx.MapRotations.Add(new MapRotation
            {
                MapRotationId = rotationId,
                GameType = (int)GameType.CallOfDuty4,
                Title = "Rotation",
                GameMode = "dm",
                Version = 1,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });

            ctx.GameServers.Add(new GameServer
            {
                GameServerId = serverId,
                Title = "Server",
                GameType = (int)GameType.CallOfDuty4,
                Hostname = "127.0.0.1",
                QueryPort = 28960
            });

            ctx.MapRotationServerAssignments.Add(new MapRotationServerAssignment
            {
                MapRotationServerAssignmentId = assignmentId,
                MapRotationId = rotationId,
                GameServerId = serverId,
                DeploymentState = (int)DeploymentState.Removed,
                ActivationState = (int)ActivationState.Inactive,
                UnassignedAt = DateTime.UtcNow.AddDays(-91),
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });

            ctx.MapRotationAssignmentOperations.Add(new MapRotationAssignmentOperation
            {
                MapRotationAssignmentOperationId = operationId,
                MapRotationServerAssignmentId = assignmentId,
                OperationType = (int)AssignmentOperationType.Remove,
                Status = (int)AssignmentOperationStatus.Succeeded,
                StartedAt = DateTime.UtcNow.AddDays(-92),
                CompletedAt = DateTime.UtcNow.AddDays(-91)
            });

            ctx.SaveChanges();
        });

        var response = await _client.DeleteAsync($"/v1.0/map-rotations/assignments/{assignmentId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PortalDbContext>();

        var assignment = await db.MapRotationServerAssignments
            .FirstOrDefaultAsync(a => a.MapRotationServerAssignmentId == assignmentId);
        var operation = await db.MapRotationAssignmentOperations
            .FirstOrDefaultAsync(op => op.MapRotationAssignmentOperationId == operationId);

        Assert.Null(assignment);
        Assert.Null(operation);
    }

    [Fact]
    public async Task DeleteServerAssignment_RemovesAssignment_WhenRemovedAssignmentHasNullUnassignedAtPastRetentionWindow()
    {
        var rotationId = Guid.NewGuid();
        var serverId = Guid.NewGuid();
        var assignmentId = Guid.NewGuid();

        _factory.SeedDatabase(ctx =>
        {
            ctx.MapRotations.Add(new MapRotation
            {
                MapRotationId = rotationId,
                GameType = (int)GameType.CallOfDuty4,
                Title = "Rotation",
                GameMode = "dm",
                Version = 1,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });

            ctx.GameServers.Add(new GameServer
            {
                GameServerId = serverId,
                Title = "Server",
                GameType = (int)GameType.CallOfDuty4,
                Hostname = "127.0.0.1",
                QueryPort = 28960
            });

            ctx.MapRotationServerAssignments.Add(new MapRotationServerAssignment
            {
                MapRotationServerAssignmentId = assignmentId,
                MapRotationId = rotationId,
                GameServerId = serverId,
                DeploymentState = (int)DeploymentState.Removed,
                ActivationState = (int)ActivationState.Inactive,
                UnassignedAt = null,
                CreatedAt = DateTime.UtcNow.AddDays(-92),
                UpdatedAt = DateTime.UtcNow.AddDays(-91)
            });

            ctx.SaveChanges();
        });

        var response = await _client.DeleteAsync($"/v1.0/map-rotations/assignments/{assignmentId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PortalDbContext>();

        var assignment = await db.MapRotationServerAssignments
            .FirstOrDefaultAsync(a => a.MapRotationServerAssignmentId == assignmentId);

        Assert.Null(assignment);
    }

    [Fact]
    public async Task GetServerAssignment_ReturnsOk_WhenExists()
    {
        var rotationId = Guid.NewGuid();
        var serverId = Guid.NewGuid();
        var assignmentId = Guid.NewGuid();
        _factory.SeedDatabase(ctx =>
        {
            ctx.MapRotations.Add(new MapRotation
            {
                MapRotationId = rotationId,
                GameType = (int)GameType.CallOfDuty4,
                Title = "Rotation",
                GameMode = "dm",
                Version = 1,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });
            ctx.GameServers.Add(new GameServer
            {
                GameServerId = serverId,
                Title = "Server",
                GameType = (int)GameType.CallOfDuty4,
                Hostname = "127.0.0.1",
                QueryPort = 28960
            });
            ctx.MapRotationServerAssignments.Add(new MapRotationServerAssignment
            {
                MapRotationServerAssignmentId = assignmentId,
                MapRotationId = rotationId,
                GameServerId = serverId,
                DeploymentState = (int)DeploymentState.Pending,
                ActivationState = (int)ActivationState.Inactive,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });
            ctx.SaveChanges();
        });

        var response = await _client.GetAsync($"/v1.0/map-rotations/assignments/{assignmentId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task GetAssignmentOperations_ReturnsOk()
    {
        var rotationId = Guid.NewGuid();
        var serverId = Guid.NewGuid();
        var assignmentId = Guid.NewGuid();
        var operationId = Guid.NewGuid();
        _factory.SeedDatabase(ctx =>
        {
            ctx.MapRotations.Add(new MapRotation
            {
                MapRotationId = rotationId,
                GameType = (int)GameType.CallOfDuty4,
                Title = "Rotation",
                GameMode = "dm",
                Version = 1,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });
            ctx.GameServers.Add(new GameServer
            {
                GameServerId = serverId,
                Title = "Server",
                GameType = (int)GameType.CallOfDuty4,
                Hostname = "127.0.0.1",
                QueryPort = 28960
            });
            ctx.MapRotationServerAssignments.Add(new MapRotationServerAssignment
            {
                MapRotationServerAssignmentId = assignmentId,
                MapRotationId = rotationId,
                GameServerId = serverId,
                DeploymentState = (int)DeploymentState.Syncing,
                ActivationState = (int)ActivationState.Inactive,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });
            ctx.MapRotationAssignmentOperations.Add(new MapRotationAssignmentOperation
            {
                MapRotationAssignmentOperationId = operationId,
                MapRotationServerAssignmentId = assignmentId,
                OperationType = (int)AssignmentOperationType.Sync,
                Status = (int)AssignmentOperationStatus.InProgress,
                StartedAt = DateTime.UtcNow
            });
            ctx.SaveChanges();
        });

        var response = await _client.GetAsync($"/v1.0/map-rotations/assignments/{assignmentId}/operations");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task CreateMapRotation_ReturnsBadRequest_WhenMapIdsInvalid()
    {
        var dto = new CreateMapRotationDto(GameType.CallOfDuty4, "Bad Maps Rotation", "dm")
        {
            MapIds = [Guid.NewGuid()]
        };

        var json = JsonConvert.SerializeObject(dto);
        var content = new StringContent(json, Encoding.UTF8, "application/json");

        var response = await _client.PostAsync("/v1.0/map-rotations", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("INVALID_MAP_IDS", body);
    }

    [Fact]
    public async Task CreateMapRotation_ReturnsBadRequest_WhenMapGameTypeMismatch()
    {
        var mapId = Guid.NewGuid();
        _factory.SeedDatabase(ctx =>
        {
            ctx.Maps.Add(new Map
            {
                MapId = mapId,
                GameType = (int)GameType.CallOfDuty5,
                MapName = "mp_cod5map"
            });
            ctx.SaveChanges();
        });

        var dto = new CreateMapRotationDto(GameType.CallOfDuty4, "Mismatched Rotation", "dm")
        {
            MapIds = [mapId]
        };

        var json = JsonConvert.SerializeObject(dto);
        var content = new StringContent(json, Encoding.UTF8, "application/json");

        var response = await _client.PostAsync("/v1.0/map-rotations", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("MAP_GAME_TYPE_MISMATCH", body);
    }

    [Fact]
    public async Task DeleteMapRotation_ReturnsNonSuccess_WhenActiveAssignmentsExist()
    {
        var rotationId = Guid.NewGuid();
        var serverId = Guid.NewGuid();
        var assignmentId = Guid.NewGuid();
        _factory.SeedDatabase(ctx =>
        {
            ctx.GameServers.Add(new GameServer
            {
                GameServerId = serverId,
                Title = "Server",
                GameType = (int)GameType.CallOfDuty4,
                Hostname = "127.0.0.1",
                QueryPort = 28960
            });
            ctx.MapRotations.Add(new MapRotation
            {
                MapRotationId = rotationId,
                GameType = (int)GameType.CallOfDuty4,
                Title = "Active Rotation",
                GameMode = "dm",
                Version = 1,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });
            ctx.SaveChanges();

            ctx.MapRotationServerAssignments.Add(new MapRotationServerAssignment
            {
                MapRotationServerAssignmentId = assignmentId,
                MapRotationId = rotationId,
                GameServerId = serverId,
                DeploymentState = (int)DeploymentState.Synced,
                ActivationState = (int)ActivationState.Inactive,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });
            ctx.SaveChanges();
        });

        var response = await _client.DeleteAsync($"/v1.0/map-rotations/{rotationId}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task CreateAssignmentOperation_ReturnsBadRequest_WhenAssignmentMissing()
    {
        var dto = new CreateMapRotationAssignmentOperationDto(Guid.NewGuid(), AssignmentOperationType.Sync);

        var json = JsonConvert.SerializeObject(dto);
        var content = new StringContent(json, Encoding.UTF8, "application/json");

        var response = await _client.PostAsync("/v1.0/map-rotations/assignments/operations", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("ASSIGNMENT_NOT_FOUND", body);
    }
}
