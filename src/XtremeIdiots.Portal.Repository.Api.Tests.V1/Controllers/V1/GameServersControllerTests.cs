using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using Xunit;
using XtremeIdiots.Portal.Repository.Abstractions.Constants.V1;
using XtremeIdiots.Portal.Repository.Abstractions.Interfaces.V1;
using XtremeIdiots.Portal.Repository.Abstractions.Models.V1.GameServers;
using XtremeIdiots.Portal.Repository.Api.Tests.V1.TestHelpers;
using XtremeIdiots.Portal.Repository.DataLib;
using XtremeIdiots.Portal.Repository.Api.V1.Services;
using XtremeIdiots.Portal.Repository.Api.V1.Services.Caching;
using XtremeIdiots.Portal.RepositoryWebApi.Controllers.V1;

namespace XtremeIdiots.Portal.Repository.Api.Tests.V1.Controllers.V1;

public class GameServersControllerTests
{
    [Fact]
    public async Task TeamSpeakServerRejectsGameFeatureToggles()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var api = (IGameServersApi)CreateController(context);
        var dto = new CreateGameServerDto("Voice", GameType.TeamSpeak3, "localhost", 9987);
        Assert.Equal(HttpStatusCode.Created, (await api.CreateGameServer(dto)).StatusCode);
        foreach (var invalid in new[]
        {
            dto with { ServerListEnabled = true }, dto with { RconEnabled = true },
            dto with { FileTransportEnabled = true },
            dto with { AgentEnabled = true }, dto with { BanFileSyncEnabled = true }
        })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await api.CreateGameServer(invalid)).StatusCode);
        }
        Assert.Single(context.GameServers);
    }

    private GameServersController CreateController(PortalDbContext context)
    {
        var readService = new GameServerReadService(context);
        return new GameServersController(context, readService, new NoOpRepositoryCacheInvalidator());
    }

    [Fact]
    public async Task GetGameServer_WithValidId_ReturnsOk()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var gameServerId = Guid.NewGuid();
        context.GameServers.Add(new GameServer
        {
            GameServerId = gameServerId,
            Title = "Test Server",
            GameType = (int)GameType.CallOfDuty4,
            Hostname = "localhost",
            QueryPort = 28960,
            Deleted = false
        });
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServersApi)controller;
        var result = await api.GetGameServer(gameServerId);

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
    }

    [Fact]
    public async Task GetGameServer_AgentEnabledDefaultsFalse()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var gameServerId = Guid.NewGuid();
        context.GameServers.Add(new GameServer
        {
            GameServerId = gameServerId,
            Title = "Test Server",
            GameType = (int)GameType.CallOfDuty4,
            Hostname = "localhost",
            QueryPort = 28960,
            Deleted = false
        });
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServersApi)controller;
        var result = await api.GetGameServer(gameServerId);

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        Assert.False(result.Result!.Data!.AgentEnabled);
    }

    [Fact]
    public async Task GetGameServer_AgentEnabledTrue_MapsCorrectly()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var gameServerId = Guid.NewGuid();
        context.GameServers.Add(new GameServer
        {
            GameServerId = gameServerId,
            Title = "Agent Server",
            GameType = (int)GameType.CallOfDuty4,
            Hostname = "localhost",
            QueryPort = 28960,
            AgentEnabled = true,
            Deleted = false
        });
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServersApi)controller;
        var result = await api.GetGameServer(gameServerId);

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        Assert.True(result.Result!.Data!.AgentEnabled);
    }

    [Fact]
    public async Task GetGameServer_WithInvalidId_ReturnsNotFound()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var controller = CreateController(context);
        var api = (IGameServersApi)controller;
        var result = await api.GetGameServer(Guid.NewGuid());

        Assert.Equal(HttpStatusCode.NotFound, result.StatusCode);
    }

    [Fact]
    public async Task GetGameServer_DeletedServer_ReturnsNotFound()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var gameServerId = Guid.NewGuid();
        context.GameServers.Add(new GameServer
        {
            GameServerId = gameServerId,
            Title = "Deleted Server",
            GameType = (int)GameType.CallOfDuty4,
            Hostname = "localhost",
            QueryPort = 28960,
            Deleted = true
        });
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServersApi)controller;
        var result = await api.GetGameServer(gameServerId);

        Assert.Equal(HttpStatusCode.NotFound, result.StatusCode);
    }

    [Fact]
    public async Task GetGameServers_ReturnsCollection()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        context.GameServers.Add(new GameServer
        {
            GameServerId = Guid.NewGuid(),
            Title = "Server 1",
            GameType = (int)GameType.CallOfDuty4,
            Hostname = "host1",
            QueryPort = 28960,
            Deleted = false
        });
        context.GameServers.Add(new GameServer
        {
            GameServerId = Guid.NewGuid(),
            Title = "Server 2",
            GameType = (int)GameType.CallOfDuty4,
            Hostname = "host2",
            QueryPort = 28961,
            Deleted = false
        });
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServersApi)controller;
        var result = await api.GetGameServers(null, null, null, 0, 20, null);

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
    }

    [Fact]
    public async Task CreateGameServer_CreatesEntity()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var controller = CreateController(context);
        var api = (IGameServersApi)controller;

        var dto = new CreateGameServerDto("New Server", GameType.CallOfDuty4, "newhost", 28960);

        var result = await api.CreateGameServer(dto);

        Assert.Equal(HttpStatusCode.Created, result.StatusCode);
        Assert.Single(context.GameServers);
    }

    [Fact]
    public async Task CreateGameServer_MapsAllFieldsToEntity()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var controller = CreateController(context);
        var api = (IGameServersApi)controller;

        var dto = new CreateGameServerDto("Full Server", GameType.CallOfDuty4, "fullhost", 28960)
        {
            Platform = GameServerPlatform.Linux,
            ServerListPosition = 5,
            AgentEnabled = true,
            FileTransportEnabled = true,
            FileTransportType = FileTransportType.Ftp,
            FtpEnabled = true,
            RconEnabled = true,
            BanFileSyncEnabled = true,
            ServerListEnabled = true
        };

        var result = await api.CreateGameServer(dto);

        Assert.Equal(HttpStatusCode.Created, result.StatusCode);
        var entity = context.GameServers.Single();
        Assert.Equal("Full Server", entity.Title);
        Assert.Equal("fullhost", entity.Hostname);
        Assert.Equal(28960, entity.QueryPort);
        Assert.Equal((int)GameType.CallOfDuty4, entity.GameType);
        Assert.Equal((int)GameServerPlatform.Linux, entity.Platform);
        Assert.Equal(5, entity.ServerListPosition);
        Assert.True(entity.AgentEnabled);
        Assert.True(entity.FileTransportEnabled);
        Assert.Equal((int)FileTransportType.Ftp, entity.FileTransportType);
        Assert.True(entity.FtpEnabled);
        Assert.True(entity.RconEnabled);
        Assert.True(entity.BanFileSyncEnabled);
        Assert.True(entity.ServerListEnabled);
    }

    [Fact]
    public async Task CreateGameServer_InvalidPlatformValue_NormalizesToUnknown()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var controller = CreateController(context);
        var api = (IGameServersApi)controller;

        var dto = new CreateGameServerDto("Server", GameType.CallOfDuty4, "host", 28960)
        {
            Platform = (GameServerPlatform)999
        };

        var result = await api.CreateGameServer(dto);

        Assert.Equal(HttpStatusCode.Created, result.StatusCode);
        var entity = context.GameServers.Single();
        Assert.Equal((int)GameServerPlatform.Unknown, entity.Platform);
    }

    [Fact]
    public async Task CreateGameServer_LegacyTransportFlagOnly_ReturnsBadRequest()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var controller = CreateController(context);
        var api = (IGameServersApi)controller;

        var dto = new CreateGameServerDto("Legacy Transport Flag Server", GameType.CallOfDuty4, "legacy-host", 28960)
        {
            FtpEnabled = true,
            RconEnabled = true,
            AgentEnabled = true
        };

        var result = await api.CreateGameServer(dto);

        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Empty(context.GameServers);
    }

    [Fact]
    public async Task CreateGameServer_TransportNativeSftp_PersistsSftpAndDisablesLegacyFtp()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var controller = CreateController(context);
        var api = (IGameServersApi)controller;

        var dto = new CreateGameServerDto("SFTP Server", GameType.CallOfDuty4, "sftp-host", 28960)
        {
            FileTransportEnabled = true,
            FileTransportType = FileTransportType.Sftp,
            RconEnabled = true,
            AgentEnabled = true,
            BanFileSyncEnabled = true
        };

        var result = await api.CreateGameServer(dto);

        Assert.Equal(HttpStatusCode.Created, result.StatusCode);
        var entity = context.GameServers.Single();
        Assert.True(entity.FileTransportEnabled);
        Assert.Equal((int)FileTransportType.Sftp, entity.FileTransportType);
        Assert.False(entity.FtpEnabled);
        Assert.True(entity.AgentEnabled);
        Assert.True(entity.BanFileSyncEnabled);
    }

    [Fact]
    public async Task CreateGameServer_MixedPayload_TransportFieldsTakePrecedence()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var controller = CreateController(context);
        var api = (IGameServersApi)controller;

        var dto = new CreateGameServerDto("Mixed Server", GameType.CallOfDuty4, "mixed-host", 28960)
        {
            FtpEnabled = true,
            FileTransportEnabled = true,
            FileTransportType = FileTransportType.Sftp,
            RconEnabled = true,
            AgentEnabled = true
        };

        var result = await api.CreateGameServer(dto);

        Assert.Equal(HttpStatusCode.Created, result.StatusCode);
        var entity = context.GameServers.Single();
        Assert.True(entity.FileTransportEnabled);
        Assert.Equal((int)FileTransportType.Sftp, entity.FileTransportType);
        Assert.False(entity.FtpEnabled);
    }

    [Fact]
    public async Task CreateGameServer_WithAgentEnabled_PersistsValue()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var controller = CreateController(context);
        var api = (IGameServersApi)controller;

        var dto = new CreateGameServerDto("Agent Server", GameType.CallOfDuty4, "newhost", 28960)
        {
            AgentEnabled = true,
            FileTransportEnabled = true,
            FileTransportType = FileTransportType.Ftp,
            FtpEnabled = true,
            RconEnabled = true
        };

        var result = await api.CreateGameServer(dto);

        Assert.Equal(HttpStatusCode.Created, result.StatusCode);
        var entity = context.GameServers.Single();
        Assert.True(entity.AgentEnabled);
    }

    [Fact]
    public async Task CreateGameServers_CreatesMultiple()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var controller = CreateController(context);
        var api = (IGameServersApi)controller;

        var dtos = new List<CreateGameServerDto>
        {
            new("Server A", GameType.CallOfDuty4, "hostA", 28960),
            new("Server B", GameType.CallOfDuty4, "hostB", 28961)
        };

        var result = await api.CreateGameServers(dtos);

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        Assert.Equal(2, context.GameServers.Count());
    }

    [Fact]
    public async Task UpdateGameServer_WithValidId_ReturnsOk()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var gameServerId = Guid.NewGuid();
        context.GameServers.Add(new GameServer
        {
            GameServerId = gameServerId,
            Title = "Original Title",
            GameType = (int)GameType.CallOfDuty4,
            Hostname = "localhost",
            QueryPort = 28960
        });
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServersApi)controller;

        var editDto = new EditGameServerDto(gameServerId)
        {
            Title = "Updated Title"
        };

        var result = await api.UpdateGameServer(editDto);

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
    }

    [Fact]
    public async Task UpdateGameServer_AgentEnabled_UpdatesValue()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var gameServerId = Guid.NewGuid();
        context.GameServers.Add(new GameServer
        {
            GameServerId = gameServerId,
            Title = "Server",
            GameType = (int)GameType.CallOfDuty4,
            Hostname = "localhost",
            QueryPort = 28960,
            AgentEnabled = false,
            FileTransportEnabled = true,
            FileTransportType = (int)FileTransportType.Ftp,
            FtpEnabled = true,
            RconEnabled = true
        });
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServersApi)controller;

        var editDto = new EditGameServerDto(gameServerId)
        {
            AgentEnabled = true
        };

        var result = await api.UpdateGameServer(editDto);

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        var entity = context.GameServers.Single();
        Assert.True(entity.AgentEnabled);
    }

    [Fact]
    public async Task UpdateGameServer_PlatformPatch_UpdatesValue()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var gameServerId = Guid.NewGuid();
        context.GameServers.Add(new GameServer
        {
            GameServerId = gameServerId,
            Title = "Server",
            GameType = (int)GameType.CallOfDuty4,
            Platform = (int)GameServerPlatform.Windows,
            Hostname = "localhost",
            QueryPort = 28960
        });
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServersApi)controller;

        var editDto = new EditGameServerDto(gameServerId)
        {
            Platform = GameServerPlatform.Linux
        };

        var result = await api.UpdateGameServer(editDto);

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        var entity = context.GameServers.Single();
        Assert.Equal((int)GameServerPlatform.Linux, entity.Platform);
    }

    [Fact]
    public async Task UpdateGameServer_InvalidPlatformValue_NormalizesToUnknown()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var gameServerId = Guid.NewGuid();
        context.GameServers.Add(new GameServer
        {
            GameServerId = gameServerId,
            Title = "Server",
            GameType = (int)GameType.CallOfDuty4,
            Platform = (int)GameServerPlatform.Windows,
            Hostname = "localhost",
            QueryPort = 28960
        });
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServersApi)controller;

        var editDto = new EditGameServerDto(gameServerId)
        {
            Platform = (GameServerPlatform)999
        };

        var result = await api.UpdateGameServer(editDto);

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        var entity = context.GameServers.Single();
        Assert.Equal((int)GameServerPlatform.Unknown, entity.Platform);
    }

    [Fact]
    public async Task UpdateGameServer_WithInvalidId_ReturnsNotFound()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var controller = CreateController(context);
        var api = (IGameServersApi)controller;

        var editDto = new EditGameServerDto(Guid.NewGuid())
        {
            Title = "Updated Title"
        };

        var result = await api.UpdateGameServer(editDto);

        Assert.Equal(HttpStatusCode.NotFound, result.StatusCode);
    }

    [Fact]
    public async Task DeleteGameServer_WithInvalidId_ReturnsNotFound()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var controller = CreateController(context);
        var api = (IGameServersApi)controller;
        var result = await api.DeleteGameServer(Guid.NewGuid());

        Assert.Equal(HttpStatusCode.NotFound, result.StatusCode);
    }

    [Fact]
    public async Task GetGameServers_AgentEnabledFilter_ReturnsOnlyAgentEnabled()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        context.GameServers.Add(new GameServer
        {
            GameServerId = Guid.NewGuid(),
            Title = "Agent Server",
            GameType = (int)GameType.CallOfDuty4,
            Hostname = "host1",
            QueryPort = 28960,
            AgentEnabled = true,
            Deleted = false
        });
        context.GameServers.Add(new GameServer
        {
            GameServerId = Guid.NewGuid(),
            Title = "Normal Server",
            GameType = (int)GameType.CallOfDuty4,
            Hostname = "host2",
            QueryPort = 28961,
            AgentEnabled = false,
            Deleted = false
        });
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServersApi)controller;
        var result = await api.GetGameServers(null, null, GameServerFilter.AgentEnabled, 0, 20, null);

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        var items = result.Result!.Data!.Items!.ToList();
        Assert.Single(items);
        Assert.Equal("Agent Server", items[0].Title);
        Assert.True(items[0].AgentEnabled);
    }

    [Fact]
    public async Task GetGameServers_FileTransportEnabledFilter_ReturnsOnlyTransportNative()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        context.GameServers.Add(new GameServer
        {
            GameServerId = Guid.NewGuid(),
            Title = "Legacy Transport Flag",
            GameType = (int)GameType.CallOfDuty4,
            Hostname = "legacy-host",
            QueryPort = 28960,
            FtpEnabled = true,
            Deleted = false
        });
        context.GameServers.Add(new GameServer
        {
            GameServerId = Guid.NewGuid(),
            Title = "Native SFTP",
            GameType = (int)GameType.CallOfDuty4,
            Hostname = "sftp-host",
            QueryPort = 28961,
            FileTransportEnabled = true,
            FileTransportType = (int)FileTransportType.Sftp,
            Deleted = false
        });
        context.GameServers.Add(new GameServer
        {
            GameServerId = Guid.NewGuid(),
            Title = "No Transport",
            GameType = (int)GameType.CallOfDuty4,
            Hostname = "none-host",
            QueryPort = 28962,
            Deleted = false
        });
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServersApi)controller;
        var result = await api.GetGameServers(null, null, GameServerFilter.FileTransportEnabled, 0, 20, null);

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        var items = result.Result!.Data!.Items!.Select(i => i.Title).ToArray();
        Assert.DoesNotContain("Legacy Transport Flag", items);
        Assert.Contains("Native SFTP", items);
        Assert.DoesNotContain("No Transport", items);
    }

    [Fact]
    public async Task CreateGameServer_AgentEnabledWithoutLegacyTransportFlag_ReturnsBadRequest()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var controller = CreateController(context);
        var api = (IGameServersApi)controller;

        var dto = new CreateGameServerDto("Server", GameType.CallOfDuty4, "host", 28960)
        {
            AgentEnabled = true,
            FtpEnabled = false,
            RconEnabled = true
        };

        var result = await api.CreateGameServer(dto);

        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Empty(context.GameServers);
    }

    [Fact]
    public async Task CreateGameServer_AgentEnabledWithoutRcon_ReturnsBadRequest()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var controller = CreateController(context);
        var api = (IGameServersApi)controller;

        var dto = new CreateGameServerDto("Server", GameType.CallOfDuty4, "host", 28960)
        {
            AgentEnabled = true,
            FtpEnabled = true,
            RconEnabled = false
        };

        var result = await api.CreateGameServer(dto);

        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Empty(context.GameServers);
    }

    [Fact]
    public async Task CreateGameServer_BanFileSyncWithoutAgent_ReturnsBadRequest()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var controller = CreateController(context);
        var api = (IGameServersApi)controller;

        var dto = new CreateGameServerDto("Server", GameType.CallOfDuty4, "host", 28960)
        {
            BanFileSyncEnabled = true,
            AgentEnabled = false,
            FtpEnabled = true,
            RconEnabled = true
        };

        var result = await api.CreateGameServer(dto);

        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Empty(context.GameServers);
    }

    [Fact]
    public async Task CreateGameServer_BanFileSyncWithoutFileTransport_ReturnsBadRequest()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var controller = CreateController(context);
        var api = (IGameServersApi)controller;

        var dto = new CreateGameServerDto("Server", GameType.CallOfDuty4, "host", 28960)
        {
            BanFileSyncEnabled = true,
            AgentEnabled = true,
            FtpEnabled = false,
            RconEnabled = true
        };

        var result = await api.CreateGameServer(dto);

        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Empty(context.GameServers);
    }

    [Fact]
    public async Task CreateGameServer_ValidToggleCombination_Succeeds()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var controller = CreateController(context);
        var api = (IGameServersApi)controller;

        var dto = new CreateGameServerDto("Server", GameType.CallOfDuty4, "host", 28960)
        {
            FileTransportEnabled = true,
            FileTransportType = FileTransportType.Ftp,
            FtpEnabled = true,
            RconEnabled = true,
            AgentEnabled = true,
            BanFileSyncEnabled = true,
            ServerListEnabled = true
        };

        var result = await api.CreateGameServer(dto);

        Assert.Equal(HttpStatusCode.Created, result.StatusCode);
        var entity = context.GameServers.Single();
        Assert.True(entity.FtpEnabled);
        Assert.True(entity.RconEnabled);
        Assert.True(entity.AgentEnabled);
        Assert.True(entity.BanFileSyncEnabled);
        Assert.True(entity.ServerListEnabled);
    }

    [Fact]
    public async Task UpdateGameServer_DisablingLegacyTransportFlag_DoesNotCascadeWhenTransportRemainsEnabled()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var gameServerId = Guid.NewGuid();
        context.GameServers.Add(new GameServer
        {
            GameServerId = gameServerId,
            Title = "Server",
            GameType = (int)GameType.CallOfDuty4,
            Hostname = "localhost",
            QueryPort = 28960,
            FileTransportEnabled = true,
            FileTransportType = (int)FileTransportType.Ftp,
            FtpEnabled = true,
            RconEnabled = true,
            AgentEnabled = true,
            BanFileSyncEnabled = true
        });
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServersApi)controller;

        var editDto = new EditGameServerDto(gameServerId)
        {
            FtpEnabled = false
        };

        var result = await api.UpdateGameServer(editDto);

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        var entity = context.GameServers.Single();
        Assert.True(entity.FtpEnabled);
        Assert.True(entity.AgentEnabled);
        Assert.True(entity.BanFileSyncEnabled);
    }

    [Fact]
    public async Task UpdateGameServer_DisablingRcon_CascadesAgent()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var gameServerId = Guid.NewGuid();
        context.GameServers.Add(new GameServer
        {
            GameServerId = gameServerId,
            Title = "Server",
            GameType = (int)GameType.CallOfDuty4,
            Hostname = "localhost",
            QueryPort = 28960,
            FileTransportEnabled = true,
            FileTransportType = (int)FileTransportType.Ftp,
            FtpEnabled = true,
            RconEnabled = true,
            AgentEnabled = true,
            BanFileSyncEnabled = true
        });
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServersApi)controller;

        var editDto = new EditGameServerDto(gameServerId)
        {
            RconEnabled = false
        };

        var result = await api.UpdateGameServer(editDto);

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        var entity = context.GameServers.Single();
        Assert.True(entity.FtpEnabled);
        Assert.False(entity.RconEnabled);
        Assert.False(entity.AgentEnabled);
        Assert.False(entity.BanFileSyncEnabled);
    }

    [Fact]
    public async Task UpdateGameServer_DisablingAgent_CascadesBanFileSync()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var gameServerId = Guid.NewGuid();
        context.GameServers.Add(new GameServer
        {
            GameServerId = gameServerId,
            Title = "Server",
            GameType = (int)GameType.CallOfDuty4,
            Hostname = "localhost",
            QueryPort = 28960,
            FileTransportEnabled = true,
            FileTransportType = (int)FileTransportType.Ftp,
            FtpEnabled = true,
            RconEnabled = true,
            AgentEnabled = true,
            BanFileSyncEnabled = true
        });
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServersApi)controller;

        var editDto = new EditGameServerDto(gameServerId)
        {
            AgentEnabled = false
        };

        var result = await api.UpdateGameServer(editDto);

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        var entity = context.GameServers.Single();
        Assert.True(entity.FtpEnabled);
        Assert.True(entity.RconEnabled);
        Assert.False(entity.AgentEnabled);
        Assert.False(entity.BanFileSyncEnabled);
    }

    [Fact]
    public async Task UpdateGameServer_EnableAgentWithPrereqs_Succeeds()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var gameServerId = Guid.NewGuid();
        context.GameServers.Add(new GameServer
        {
            GameServerId = gameServerId,
            Title = "Server",
            GameType = (int)GameType.CallOfDuty4,
            Hostname = "localhost",
            QueryPort = 28960,
            FileTransportEnabled = true,
            FileTransportType = (int)FileTransportType.Ftp,
            FtpEnabled = true,
            RconEnabled = true,
            AgentEnabled = false,
            BanFileSyncEnabled = false
        });
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServersApi)controller;

        var editDto = new EditGameServerDto(gameServerId)
        {
            AgentEnabled = true
        };

        var result = await api.UpdateGameServer(editDto);

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        var entity = context.GameServers.Single();
        Assert.True(entity.AgentEnabled);
    }

    [Fact]
    public async Task UpdateGameServer_MixedPayload_TransportFieldsAreAuthoritative()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var gameServerId = Guid.NewGuid();
        context.GameServers.Add(new GameServer
        {
            GameServerId = gameServerId,
            Title = "Server",
            GameType = (int)GameType.CallOfDuty4,
            Hostname = "localhost",
            QueryPort = 28960,
            FtpEnabled = true,
            FileTransportEnabled = true,
            FileTransportType = (int)FileTransportType.Ftp,
            RconEnabled = true,
            AgentEnabled = true
        });
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServersApi)controller;

        var editDto = new EditGameServerDto(gameServerId)
        {
            FtpEnabled = true,
            FileTransportEnabled = true,
            FileTransportType = FileTransportType.Sftp
        };

        var result = await api.UpdateGameServer(editDto);

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        var entity = context.GameServers.Single();
        Assert.True(entity.FileTransportEnabled);
        Assert.Equal((int)FileTransportType.Sftp, entity.FileTransportType);
        Assert.False(entity.FtpEnabled);
    }

    [Fact]
    public async Task UpdateGameServer_TypeOnlyPatch_OnLegacyFtpRow_PreservesTransportEnabled()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var gameServerId = Guid.NewGuid();
        context.GameServers.Add(new GameServer
        {
            GameServerId = gameServerId,
            Title = "Legacy Server",
            GameType = (int)GameType.CallOfDuty4,
            Hostname = "localhost",
            QueryPort = 28960,
            FtpEnabled = true,
            FileTransportEnabled = false,
            FileTransportType = (int)FileTransportType.Unknown,
            RconEnabled = true,
            AgentEnabled = true,
            BanFileSyncEnabled = true
        });
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServersApi)controller;

        var editDto = new EditGameServerDto(gameServerId)
        {
            FileTransportType = FileTransportType.Sftp
        };

        var result = await api.UpdateGameServer(editDto);

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        var entity = context.GameServers.Single();
        Assert.True(entity.FileTransportEnabled);
        Assert.Equal((int)FileTransportType.Sftp, entity.FileTransportType);
        Assert.False(entity.FtpEnabled);
        Assert.True(entity.AgentEnabled);
        Assert.True(entity.BanFileSyncEnabled);
    }

    [Fact]
    public async Task UpdateGameServer_DisablingFileTransport_CascadesAgentAndBanFileSync()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var gameServerId = Guid.NewGuid();
        context.GameServers.Add(new GameServer
        {
            GameServerId = gameServerId,
            Title = "Server",
            GameType = (int)GameType.CallOfDuty4,
            Hostname = "localhost",
            QueryPort = 28960,
            FileTransportEnabled = true,
            FileTransportType = (int)FileTransportType.Sftp,
            RconEnabled = true,
            AgentEnabled = true,
            BanFileSyncEnabled = true
        });
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServersApi)controller;

        var editDto = new EditGameServerDto(gameServerId)
        {
            FileTransportEnabled = false
        };

        var result = await api.UpdateGameServer(editDto);

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        var entity = context.GameServers.Single();
        Assert.False(entity.FileTransportEnabled);
        Assert.False(entity.AgentEnabled);
        Assert.False(entity.BanFileSyncEnabled);
    }

    [Fact]
    public async Task CreateGameServer_AgentEnabledWithoutFileTransport_ReturnsBadRequest()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var controller = CreateController(context);
        var api = (IGameServersApi)controller;

        var dto = new CreateGameServerDto("Server", GameType.CallOfDuty4, "host", 28960)
        {
            AgentEnabled = true,
            FileTransportEnabled = false,
            RconEnabled = true
        };

        var result = await api.CreateGameServer(dto);

        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Empty(context.GameServers);
    }

    [Fact]
    public void FileTransportType_DeserializesFromString_WithNewtonsoft()
    {
        var json = /*lang=json,strict*/ "{\"title\":\"Server\",\"gameType\":\"CallOfDuty4\",\"hostname\":\"host\",\"queryPort\":28960,\"fileTransportEnabled\":true,\"fileTransportType\":\"Sftp\"}";

        var dto = JsonConvert.DeserializeObject<CreateGameServerDto>(json);

        Assert.NotNull(dto);
        Assert.Equal(FileTransportType.Sftp, dto.FileTransportType);
    }

    [Fact]
    public void FileTransportType_SerializesAsString_WithSystemTextJson()
    {
        var dto = new CreateGameServerDto("Server", GameType.CallOfDuty4, "host", 28960)
        {
            FileTransportEnabled = true,
            FileTransportType = FileTransportType.Sftp
        };

        var json = System.Text.Json.JsonSerializer.Serialize(dto);

        Assert.Contains("\"FileTransportType\":\"Sftp\"", json);
    }

    [Fact]
    public void GameServerPlatform_DeserializesFromString_WithNewtonsoft()
    {
        var json = /*lang=json,strict*/ "{\"title\":\"Server\",\"gameType\":\"CallOfDuty4\",\"platform\":\"Linux\",\"hostname\":\"host\",\"queryPort\":28960}";

        var dto = JsonConvert.DeserializeObject<CreateGameServerDto>(json);

        Assert.NotNull(dto);
        Assert.Equal(GameServerPlatform.Linux, dto.Platform);
    }

    [Fact]
    public void GameServerPlatform_SerializesAsString_WithSystemTextJson()
    {
        var dto = new CreateGameServerDto("Server", GameType.CallOfDuty4, "host", 28960)
        {
            Platform = GameServerPlatform.Windows
        };

        var json = System.Text.Json.JsonSerializer.Serialize(dto);

        Assert.Contains("\"Platform\":\"Windows\"", json);
    }

    [Fact]
    public async Task UpdateGameServerOrder_HappyPath_UpdatesPositions()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var id1 = Guid.NewGuid();
        var id2 = Guid.NewGuid();
        var id3 = Guid.NewGuid();

        context.GameServers.AddRange(
            new GameServer { GameServerId = id1, Title = "Server 1", GameType = (int)GameType.CallOfDuty4, Hostname = "host1", QueryPort = 28960, ServerListPosition = 0 },
            new GameServer { GameServerId = id2, Title = "Server 2", GameType = (int)GameType.CallOfDuty2, Hostname = "host2", QueryPort = 28961, ServerListPosition = 1 },
            new GameServer { GameServerId = id3, Title = "Server 3", GameType = (int)GameType.CallOfDuty4, Hostname = "host3", QueryPort = 28962, ServerListPosition = 2 }
        );
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServersApi)controller;

        var dto = new UpdateGameServerOrderDto { GameServerIds = [id3, id1, id2] };
        var result = await api.UpdateGameServerOrder(dto);

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        Assert.Equal(0, context.GameServers.Single(gs => gs.GameServerId == id3).ServerListPosition);
        Assert.Equal(1, context.GameServers.Single(gs => gs.GameServerId == id1).ServerListPosition);
        Assert.Equal(2, context.GameServers.Single(gs => gs.GameServerId == id2).ServerListPosition);
    }

    [Fact]
    public async Task UpdateGameServerOrder_DuplicateIds_ReturnsBadRequest()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var id1 = Guid.NewGuid();
        context.GameServers.Add(new GameServer { GameServerId = id1, Title = "Server 1", GameType = (int)GameType.CallOfDuty4, Hostname = "host1", QueryPort = 28960 });
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServersApi)controller;

        var dto = new UpdateGameServerOrderDto { GameServerIds = [id1, id1] };
        var result = await api.UpdateGameServerOrder(dto);

        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
    }

    [Fact]
    public async Task UpdateGameServerOrder_MissingServers_ReturnsBadRequest()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var id1 = Guid.NewGuid();
        var id2 = Guid.NewGuid();
        context.GameServers.AddRange(
            new GameServer { GameServerId = id1, Title = "Server 1", GameType = (int)GameType.CallOfDuty4, Hostname = "host1", QueryPort = 28960 },
            new GameServer { GameServerId = id2, Title = "Server 2", GameType = (int)GameType.CallOfDuty4, Hostname = "host2", QueryPort = 28961 }
        );
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServersApi)controller;

        // Only send one of two servers — incomplete set
        var dto = new UpdateGameServerOrderDto { GameServerIds = [id1] };
        var result = await api.UpdateGameServerOrder(dto);

        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
    }

    [Fact]
    public async Task UpdateGameServerOrder_NonExistentId_ReturnsBadRequest()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var id1 = Guid.NewGuid();
        context.GameServers.Add(new GameServer { GameServerId = id1, Title = "Server 1", GameType = (int)GameType.CallOfDuty4, Hostname = "host1", QueryPort = 28960 });
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServersApi)controller;

        // Send a non-existent ID plus one real one — count matches but ID is wrong
        var dto = new UpdateGameServerOrderDto { GameServerIds = [Guid.NewGuid()] };
        var result = await api.UpdateGameServerOrder(dto);

        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
    }

    [Fact]
    public async Task UpdateGameServerOrder_IncludesDeletedServer_ReturnsBadRequest()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var id1 = Guid.NewGuid();
        var id2 = Guid.NewGuid();
        context.GameServers.AddRange(
            new GameServer { GameServerId = id1, Title = "Active", GameType = (int)GameType.CallOfDuty4, Hostname = "host1", QueryPort = 28960, Deleted = false },
            new GameServer { GameServerId = id2, Title = "Deleted", GameType = (int)GameType.CallOfDuty4, Hostname = "host2", QueryPort = 28961, Deleted = true }
        );
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServersApi)controller;

        // Sending both IDs — but id2 is deleted so the set doesn't match non-deleted count
        var dto = new UpdateGameServerOrderDto { GameServerIds = [id1, id2] };
        var result = await api.UpdateGameServerOrder(dto);

        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
    }

    [Fact]
    public async Task UpdateGameServerOrder_EmptyListWithNoServers_ReturnsOk()
    {
        using var context = DbContextHelper.CreateInMemoryContext();

        var controller = CreateController(context);
        var api = (IGameServersApi)controller;

        var dto = new UpdateGameServerOrderDto { GameServerIds = [] };
        var result = await api.UpdateGameServerOrder(dto);

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
    }
}
