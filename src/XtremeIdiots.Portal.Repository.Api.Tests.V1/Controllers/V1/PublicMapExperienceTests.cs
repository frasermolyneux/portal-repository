using System.Data.Common;
using System.Net;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;
using XtremeIdiots.Portal.Repository.Abstractions.Constants.V1;
using XtremeIdiots.Portal.Repository.Abstractions.Interfaces.V1;
using XtremeIdiots.Portal.Repository.DataLib;
using XtremeIdiots.Portal.RepositoryWebApi.Controllers.V1;

namespace XtremeIdiots.Portal.Repository.Api.Tests.V1.Controllers.V1;

public sealed class PublicMapExperienceTests : IDisposable
{
    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private readonly PortalDbContext context;
    private readonly Commands commands = new();
    private readonly DateTime now = DateTime.UtcNow;

    public PublicMapExperienceTests()
    {
        connection.Open();
        context = new(new DbContextOptionsBuilder<PortalDbContext>().UseSqlite(connection).AddInterceptors(commands).Options);
        context.Database.EnsureCreated();
    }

    [Fact]
    public async Task Insights_AggregatePublicVotesInSql_AndKeepFamilyAndServerScopesDistinct()
    {
        var classic = Server(GameType.CallOfDuty4);
        var native = Server(GameType.CallOfDuty4x);
        var hidden = Server(GameType.CallOfDuty4, listed: false);
        var deleted = Server(GameType.CallOfDuty4);
        deleted.Deleted = true;
        var other = Server(GameType.CallOfDuty5);
        var shared = Map("mp_shared", GameType.CallOfDuty4);
        var low = Map("mp_low", GameType.CallOfDuty4);
        var cod5 = Map("mp_shared", GameType.CallOfDuty5);
        for (var i = 0; i < 5; i++)
        {
            Vote(shared, i % 2 == 0 ? classic : native, i < 4);
        }
        Vote(shared, null, true);
        Vote(shared, hidden, false);
        Vote(shared, deleted, false);
        Vote(shared, classic, false, now.AddDays(-40));
        Vote(low, native, true);
        var legacyLow = Map("mp_low", GameType.CallOfDuty4x);
        for (var i = 0; i < 4; i++)
        {
            Vote(legacyLow, classic, true);
        }
        Vote(cod5, other, false);
        Stat(classic, "mp_shared", -1, 10);
        Stat(native, "mp_shared", -2, 20);
        Stat(hidden, "mp_hidden", -1, 99);
        Stat(deleted, "mp_deleted", -1, 99);
        Stat(other, "mp_shared", -1, 30);
        await context.SaveChangesAsync();
        commands.Text.Clear();
        var api = (IMapAnalyticsApi)new MapAnalyticsController(context);

        var result = (await api.GetInsights(now.AddDays(-30), now, GameType.CallOfDuty4x)).Result!.Data!;

        Assert.Equal((11, 10, 1, 2), (result.TotalVotes, result.TotalLikes, result.TotalDislikes, result.RatedMaps));
        var popular = Assert.Single(result.Popular, m => m.MapId == shared.MapId);
        Assert.Equal(shared.MapId, popular.MapId);
        Assert.Equal(83.3, popular.Approval);
        Assert.Contains(result.Popular, r => r.MapId == low.MapId && r.Votes == 5);
        Assert.Equal(15, Assert.Single(result.Hotspots).AvgPlayers);
        Assert.Equal(2, commands.Text.Count);
        Assert.All(commands.Text, sql => Assert.Contains("GROUP BY", sql));
        Assert.DoesNotContain(commands.Text, sql => sql.Contains("PlayerId", StringComparison.OrdinalIgnoreCase));

        commands.Text.Clear();
        var votesOnly = (await api.GetVoteInsights(now.AddDays(-30), now, GameType.CallOfDuty4x)).Result!.Data!;
        Assert.Equal(result.TotalVotes, votesOnly.TotalVotes);
        Assert.Equal(result.Popular, votesOnly.Popular);
        Assert.Empty(votesOnly.Hotspots);
        Assert.Single(commands.Text);
        Assert.DoesNotContain(commands.Text, sql => sql.Contains("GameServerStats", StringComparison.OrdinalIgnoreCase));

        var scoped = (await api.GetInsights(now.AddDays(-30), now, GameType.CallOfDuty4, native.GameServerId)).Result!.Data!;
        Assert.Equal(3, scoped.TotalVotes);
        Assert.Empty(scoped.Popular);
        Assert.Equal(20, Assert.Single(scoped.Hotspots).AvgPlayers);
        Assert.Equal(HttpStatusCode.NotFound, (await api.GetInsights(now.AddDays(-30), now, gameServerId: hidden.GameServerId)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await api.GetInsights(now.AddDays(-30), now, GameType.CallOfDuty5, native.GameServerId)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await api.GetInsights(now.AddDays(-366), now)).StatusCode);
    }

    [Theory]
    [InlineData("sv_maprotation", false, false, false, false)]
    [InlineData("SV_MAPROTATION", false, false, false, false)]
    [InlineData("scr_aacp_maps_1", false, false, false, true)]
    [InlineData("sv_maprotation", true, false, false, true)]
    [InlineData("sv_maprotation", false, true, false, true)]
    [InlineData("sv_maprotation", false, false, true, true)]
    public async Task Rotations_UseOnlyUnambiguousAppliedNormalAssignments_ElseCurrentObserved(
        string variable, bool stale, bool removed, bool ambiguous, bool expectObserved)
    {
        var server = Server(GameType.CallOfDuty4x);
        var otherServer = Server(GameType.CallOfDuty4);
        var hidden = Server(GameType.CallOfDuty4x, listed: false);
        var map = Map("mp_custom", GameType.CallOfDuty4);
        map.TotalLikes = 8;
        map.TotalDislikes = 2;
        var legacy = Map("mp_custom", GameType.CallOfDuty4x);
        legacy.TotalLikes = 3;
        legacy.TotalDislikes = 2;
        var rotation = new MapRotation
        {
            MapRotationId = Guid.NewGuid(),
            GameType = (int)GameType.CallOfDuty4,
            Title = "Normal",
            GameMode = "war",
            Version = 2,
            CreatedAt = now,
            UpdatedAt = now
        };
        context.MapRotations.Add(rotation);
        context.MapRotationMaps.Add(new()
        {
            MapRotationMapId = Guid.NewGuid(),
            MapRotation = rotation,
            Map = legacy,
            SortOrder = 0
        });
        var assignment = new MapRotationServerAssignment
        {
            MapRotationServerAssignmentId = Guid.NewGuid(),
            MapRotation = rotation,
            GameServer = server,
            ConfigVariableName = variable,
            DeployedVersion = 2,
            ActivatedVersion = stale ? 1 : 2,
            CreatedAt = now,
            UpdatedAt = now,
            ActivationState = (int)ActivationState.Active,
            DeploymentState = (int)(removed ? DeploymentState.Removed : DeploymentState.Synced)
        };
        context.MapRotationServerAssignments.Add(assignment);
        if (ambiguous)
        {
            context.MapRotationServerAssignments.Add(new()
            {
                MapRotationServerAssignmentId = Guid.NewGuid(),
                MapRotation = rotation,
                GameServer = server,
                ConfigVariableName = variable,
                ActivatedVersion = 2,
                ActivationState = (int)ActivationState.Active,
                CreatedAt = now,
                UpdatedAt = now
            });
        }
        var unindexed = Map("mp_unindexed", GameType.CallOfDuty4);
        foreach (var target in new[] { server, otherServer })
        {
            var observed = new MapRotation
            {
                MapRotationId = Guid.NewGuid(),
                Source = (int)RotationSource.ServerObserved,
                GameType = 2,
                Title = "Observed",
                GameMode = "",
                Version = 1,
                CreatedAt = now,
                UpdatedAt = now,
                MapRotationMaps = [new() { MapRotationMapId = Guid.NewGuid(), Map = map, SortOrder = 0, GameMode = "dm" }]
            };
            if (target == server)
            {
                observed.MapRotationMaps.Add(new() { MapRotationMapId = Guid.NewGuid(), Map = unindexed, SortOrder = 1, GameMode = "war" });
            }
            context.MapRotationServerAssignments.Add(new()
            {
                MapRotationServerAssignmentId = Guid.NewGuid(),
                MapRotation = observed,
                GameServer = target,
                Source = (int)RotationSource.ServerObserved,
                DeploymentState = (int)DeploymentState.NotApplicable,
                ObservedAt = now,
                CreatedAt = now,
                UpdatedAt = now
            });
        }
        Stat(server, "mp_custom", -3);
        Stat(server, "mp_custom", -1);
        Stat(server, "mp_unindexed", -2);
        Stat(server, "mp_expired", -49);
        Stat(otherServer, "mp_custom", -1);
        Stat(hidden, "mp_secret", -1);
        Vote(map, server, true);
        Vote(legacy, server, false);
        Vote(legacy, otherServer, true);
        Vote(map, otherServer, true);
        Vote(map, hidden, false);
        Vote(map, null, false);
        await context.SaveChangesAsync();
        commands.Text.Clear();

        var result = (await ((IMapRotationsApi)new MapRotationsController(context)).GetPublicServerRotations()).Result!.Data!;

        var projected = Assert.Single(result.Servers, item => item.GameServerId == server.GameServerId);
        Assert.Equal(GameType.CallOfDuty4x, projected.GameType);
        Assert.False(projected.IsObservedHistory);
        Assert.True(projected.IsAvailable);
        Assert.Equal(expectObserved ? RotationSource.ServerObserved : RotationSource.PortalManaged, projected.Source);
        Assert.Equal(expectObserved ? "Observed" : "Normal", projected.RotationTitle);
        Assert.Equal(expectObserved ? new[] { "mp_custom", "mp_unindexed" } : ["mp_custom"], projected.Maps.Select(m => m.MapName));
        Assert.Equal((map.MapId, 15, 73.3d, 1, 1, 2, 50d),
            (projected.Maps[0].MapId, projected.Maps[0].Votes, projected.Maps[0].Approval,
                projected.Maps[0].ServerLikes, projected.Maps[0].ServerDislikes,
                projected.Maps[0].ServerVotes, projected.Maps[0].ServerApproval));
        var isolated = Assert.Single(result.Servers, item => item.GameServerId == otherServer.GameServerId);
        Assert.Equal((2, 0, 2, 100d),
            (isolated.Maps[0].ServerLikes, isolated.Maps[0].ServerDislikes,
                isolated.Maps[0].ServerVotes, isolated.Maps[0].ServerApproval));
        if (expectObserved)
        {
            Assert.Equal((0, 0, 0, 0d),
                (projected.Maps[1].ServerLikes, projected.Maps[1].ServerDislikes,
                    projected.Maps[1].ServerVotes, projected.Maps[1].ServerApproval));
        }
        Assert.InRange(commands.Text.Count, 4, 8);
        Assert.Single(commands.Text, sql => sql.Contains("MapRotationServerAssignments", StringComparison.OrdinalIgnoreCase)
            && sql.Contains("MapRotationMaps", StringComparison.OrdinalIgnoreCase));
        Assert.Single(commands.Text, sql => sql.Contains("MapVotes", StringComparison.OrdinalIgnoreCase)
            && sql.Contains("GROUP BY", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(commands.Text, sql => sql.Contains("GameServerStats", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Rotations_RecentPlayHistoryDoesNotSupplyCurrentRotation()
    {
        var server = Server(GameType.CallOfDuty4);
        Stat(server, "mp_recent", -1);
        await context.SaveChangesAsync();
        var api = (IMapRotationsApi)new MapRotationsController(context);
        var rotation = Assert.Single((await api.GetPublicServerRotations()).Result!.Data!.Servers);
        Assert.False(rotation.IsAvailable);
        Assert.Null(rotation.Source);
        Assert.Empty(rotation.Maps);
        Assert.Equal(1, await context.GameServerStats.CountAsync());
    }

    [Fact]
    public async Task Rotations_ObservedTokenUsesCatalogueNameForServerVotes()
    {
        var server = Server(GameType.CallOfDuty4);
        var map = Map("mp_map ", GameType.CallOfDuty4);
        Vote(map, server, true);
        var rotation = new MapRotation
        {
            MapRotationId = Guid.NewGuid(),
            Source = (int)RotationSource.ServerObserved,
            GameType = (int)GameType.CallOfDuty4,
            Title = "Observed",
            GameMode = "",
            Version = 1,
            CreatedAt = now,
            UpdatedAt = now,
            MapRotationMaps = [new() { MapRotationMapId = Guid.NewGuid(), Map = map, MapName = "mp_map", SortOrder = 0 }]
        };
        context.MapRotationServerAssignments.Add(new()
        {
            MapRotationServerAssignmentId = Guid.NewGuid(),
            MapRotation = rotation,
            GameServer = server,
            Source = (int)RotationSource.ServerObserved,
            DeploymentState = (int)DeploymentState.NotApplicable,
            ObservedAt = now,
            CreatedAt = now,
            UpdatedAt = now
        });
        await context.SaveChangesAsync();

        var result = (await ((IMapRotationsApi)new MapRotationsController(context)).GetPublicServerRotations()).Result!.Data!;
        var entry = Assert.Single(Assert.Single(result.Servers).Maps);
        Assert.Equal("mp_map", entry.MapName);
        Assert.Equal(1, entry.ServerLikes);
    }

    [Fact]
    public async Task Rotations_ExposeAppliedCod5VariantsSeparatelyWithoutClaimingAnEffectiveRotation()
    {
        var server = Server(GameType.CallOfDuty5);
        var mapA = Map("mp_a", GameType.CallOfDuty5);
        var mapB = Map("mp_b", GameType.CallOfDuty5);
        Vote(mapA, server, true);
        var small = AddManagedAssignment(server, "SCR_SMALL_ROTATION", mapA, mapB, mapA);
        var medium = AddManagedAssignment(server, "scr_med_rotation", mapB);
        var large = AddManagedAssignment(server, "scr_large_rotation", mapA);
        AddManagedAssignment(server, "scr_small_rotation", mapB).ActivationState = (int)ActivationState.Inactive;
        AddManagedAssignment(server, "scr_aacp_maps_1", mapA);
        await context.SaveChangesAsync();
        var api = (IMapRotationsApi)new MapRotationsController(context);

        var publicServer = Assert.Single((await api.GetPublicServerRotations()).Result!.Data!.Servers);
        var effective = (await api.GetEffectiveServerRotation(server.GameServerId)).Result!.Data!;

        Assert.False(publicServer.IsAvailable);
        Assert.Null(publicServer.Source);
        Assert.Empty(publicServer.Maps);
        Assert.Equal(new[] { small.MapRotationServerAssignmentId, medium.MapRotationServerAssignmentId, large.MapRotationServerAssignmentId },
            publicServer.ManagedVariants.Select(v => v.MapRotationServerAssignmentId));
        var variant = publicServer.ManagedVariants[0];
        Assert.Equal(small.MapRotationId, variant.MapRotationId);
        Assert.Equal("SCR_SMALL_ROTATION", variant.ConfigVariableName);
        Assert.Equal(small.MapRotation.Title, variant.RotationTitle);
        Assert.Equal(new[] { "mp_a", "mp_b", "mp_a" }, variant.Maps.Select(m => m.MapName));
        Assert.Equal(new[] { "war", "dm", "war" }, variant.Maps.Select(m => m.GameMode));
        Assert.Equal(1, variant.Maps[0].ServerLikes);
        Assert.Equal(publicServer.ManagedVariants.Select(v => v.MapRotationServerAssignmentId),
            effective.ManagedVariants.Select(v => v.MapRotationServerAssignmentId));
    }

    [Fact]
    public async Task Rotations_VariantUsesReferencedCod5MapWhenNamesMatch()
    {
        var server = Server(GameType.CallOfDuty5);
        var first = new Map
        {
            MapId = Guid.Parse("00000000-0000-0000-0000-000000000001"),
            MapName = "mp_shared",
            GameType = (int)GameType.CallOfDuty5,
            TotalLikes = 9
        };
        var referenced = new Map
        {
            MapId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff"),
            MapName = "mp_shared",
            GameType = (int)GameType.CallOfDuty5,
            TotalDislikes = 3
        };
        context.Maps.AddRange(first, referenced);
        Vote(referenced, server, false);
        AddManagedAssignment(server, "scr_small_rotation", referenced);
        await context.SaveChangesAsync();

        var result = (await ((IMapRotationsApi)new MapRotationsController(context)).GetPublicServerRotations()).Result!.Data!;
        var map = Assert.Single(Assert.Single(Assert.Single(result.Servers).ManagedVariants).Maps);
        Assert.Equal(referenced.MapId, map.MapId);
        Assert.Equal((0, 3, 0, 1), (map.Likes, map.Dislikes, map.ServerLikes, map.ServerDislikes));
    }

    [Fact]
    public async Task Rotations_ExcludeAmbiguousStaleInvalidAndOtherGameVariants_WithoutChangingSingleRotation()
    {
        var server = Server(GameType.CallOfDuty5);
        var other = Server(GameType.CallOfDuty4);
        var map = Map("mp_valid", GameType.CallOfDuty5);
        var wrongMap = Map("mp_wrong", GameType.CallOfDuty4);
        var normal = AddManagedAssignment(server, "sv_maprotation", map);
        AddManagedAssignment(server, "scr_small_rotation", map);
        AddManagedAssignment(server, "SCR_SMALL_ROTATION", map);
        AddManagedAssignment(server, "scr_med_rotation", map).ActivatedVersion = 0;
        AddManagedAssignment(server, "scr_large_rotation", wrongMap);
        AddManagedAssignment(other, "scr_small_rotation", wrongMap);
        await context.SaveChangesAsync();

        var api = (IMapRotationsApi)new MapRotationsController(context);
        var result = (await api.GetPublicServerRotations()).Result!.Data!;
        var projected = Assert.Single(result.Servers, s => s.GameServerId == server.GameServerId);
        Assert.True(projected.IsAvailable);
        Assert.Equal(normal.MapRotationServerAssignmentId, projected.MapRotationServerAssignmentId);
        Assert.Equal(RotationSource.PortalManaged, projected.Source);
        Assert.Single(projected.Maps);
        Assert.Empty(projected.ManagedVariants);
        Assert.Empty(Assert.Single(result.Servers, s => s.GameServerId == other.GameServerId).ManagedVariants);
    }

    [Theory]
    [InlineData("inactive")]
    [InlineData("unassigned")]
    [InlineData("removed")]
    [InlineData("staleDeployment")]
    [InlineData("staleActivation")]
    [InlineData("observed")]
    public async Task Rotations_DoNotExposeUnappliedVariants(string state)
    {
        var server = Server(GameType.CallOfDuty5);
        var assignment = AddManagedAssignment(server, "scr_small_rotation", Map("mp_test", GameType.CallOfDuty5));
        switch (state)
        {
            case "inactive": assignment.ActivationState = (int)ActivationState.Inactive; break;
            case "unassigned": assignment.UnassignedAt = now; break;
            case "removed": assignment.DeploymentState = (int)DeploymentState.Removed; break;
            case "staleDeployment": assignment.DeployedVersion = 0; break;
            case "staleActivation": assignment.ActivatedVersion = 0; break;
            case "observed": assignment.Source = (int)RotationSource.ServerObserved; break;
        }
        await context.SaveChangesAsync();

        var result = (await ((IMapRotationsApi)new MapRotationsController(context)).GetPublicServerRotations()).Result!.Data!;
        Assert.Empty(Assert.Single(result.Servers).ManagedVariants);
    }

    private MapRotationServerAssignment AddManagedAssignment(GameServer server, string variable, params Map[] maps)
    {
        var rotation = new MapRotation
        {
            MapRotationId = Guid.NewGuid(),
            GameType = server.GameType,
            Title = variable,
            GameMode = "war",
            Version = 1,
            CreatedAt = now,
            UpdatedAt = now,
            MapRotationMaps = maps.Select((map, index) => new MapRotationMap
            {
                MapRotationMapId = Guid.NewGuid(),
                Map = map,
                SortOrder = index,
                GameMode = index == 1 ? "dm" : null
            }).ToList()
        };
        var assignment = new MapRotationServerAssignment
        {
            MapRotationServerAssignmentId = Guid.NewGuid(),
            MapRotation = rotation,
            GameServer = server,
            ConfigVariableName = variable,
            DeploymentState = (int)DeploymentState.Synced,
            ActivationState = (int)ActivationState.Active,
            DeployedVersion = 1,
            ActivatedVersion = 1,
            CreatedAt = now,
            UpdatedAt = now
        };
        context.MapRotationServerAssignments.Add(assignment);
        return assignment;
    }

    private GameServer Server(GameType type, bool listed = true)
    {
        var server = new GameServer
        {
            GameServerId = Guid.NewGuid(),
            GameType = (int)type,
            Title = "Public server",
            Hostname = "localhost",
            BanFileRootPath = "",
            ServerListEnabled = listed
        };
        context.GameServers.Add(server);
        return server;
    }

    private Map Map(string name, GameType type)
    {
        var map = new Map { MapId = Guid.NewGuid(), MapName = name, GameType = (int)type };
        context.Maps.Add(map);
        return map;
    }

    private void Stat(GameServer server, string name, int hours, int players = 5)
        => context.GameServerStats.Add(new()
        {
            GameServerStatId = Guid.NewGuid(),
            GameServer = server,
            MapName = name,
            Timestamp = now.AddHours(hours),
            PlayerCount = players
        });

    private void Vote(Map map, GameServer? server, bool like, DateTime? timestamp = null)
    {
        var player = new Player { PlayerId = Guid.NewGuid(), GameType = map.GameType, FirstSeen = now, LastSeen = now };
        context.Players.Add(player);
        context.MapVotes.Add(new()
        {
            MapVoteId = Guid.NewGuid(),
            Map = map,
            Player = player,
            GameServer = server,
            Like = like,
            Timestamp = timestamp ?? now.AddHours(-1)
        });
    }

    public void Dispose()
    {
        context.Dispose();
        connection.Dispose();
    }

    private sealed class Commands : DbCommandInterceptor
    {
        public List<string> Text { get; } = [];
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Text.Add(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
