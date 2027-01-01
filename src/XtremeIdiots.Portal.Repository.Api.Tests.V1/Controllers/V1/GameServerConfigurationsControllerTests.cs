using System.Net;
using Xunit;
using XtremeIdiots.Portal.Repository.Abstractions.Constants.V1;
using XtremeIdiots.Portal.Repository.Abstractions.Interfaces.V1;
using XtremeIdiots.Portal.Repository.Abstractions.Models.V1.Configurations;
using XtremeIdiots.Portal.Repository.Api.Tests.V1.TestHelpers;
using XtremeIdiots.Portal.Repository.DataLib;
using XtremeIdiots.Portal.Repository.Api.V1.Services;
using XtremeIdiots.Portal.Repository.Api.V1.Services.Caching;
using XtremeIdiots.Portal.Repository.Api.V1.Services.Secrets;
using XtremeIdiots.Portal.Settings.Contracts.V1.Contracts.Voice;
using XtremeIdiots.Portal.RepositoryWebApi.Controllers.V1;

namespace XtremeIdiots.Portal.Repository.Api.Tests.V1.Controllers.V1;

public class GameServerConfigurationsControllerTests
{
    [Theory]
    [InlineData("teamspeak-query ")]
    [InlineData(" teamspeak-query")]
    [InlineData("teamspeak-query\t")]
    public async Task PaddedQueryNamespaceCannotPersistPlaintextOrModifyCanonicalCredentials(string configurationNamespace)
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var server = CreateTestGameServer();
        server.GameType = (int)GameType.TeamSpeak3;
        context.GameServers.Add(server);
        await context.SaveChangesAsync();
        var store = new InMemoryGameServerSecretStore();
        var api = (IGameServerConfigurationsApi)CreateController(context, store);
        var document = new TeamSpeakQuerySettingsDocument
        {
            Hostname = "query.example.test",
            Username = "query-user",
            Password = "original-query-password",
            HostKeyFingerprint = "SHA256:" + Convert.ToBase64String(new byte[32]).TrimEnd('='),
            PublicHostname = "voice.example.test",
            VirtualServerId = 1
        };
        Assert.Equal(HttpStatusCode.OK, (await api.UpsertConfiguration(server.GameServerId, "teamspeak-query",
            new UpsertConfigurationDto { Configuration = System.Text.Json.JsonSerializer.Serialize(document) })).StatusCode);
        var original = Assert.Single(context.GameServerConfigurations).Configuration;
        document.Password = "replacement-query-password";
        var result = await api.UpsertConfiguration(server.GameServerId, configurationNamespace,
            new UpsertConfigurationDto { Configuration = System.Text.Json.JsonSerializer.Serialize(document) });
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Equal(original, Assert.Single(context.GameServerConfigurations).Configuration);
        Assert.DoesNotContain("replacement-query-password", original);
        Assert.Equal("original-query-password", store.Get(server.GameServerId, "teamspeak-query-password"));
    }

    [Theory]
    [InlineData("siegeMode", /*lang=json,strict*/ """{"schemaVersion":1,"featureId":"siege-mode","enabledOverride":"Inherit","inheritGlobalRules":true,"rules":[],"ruleOverrides":[],"durationMinutesOverride":60}""")]
    [InlineData("SIEGEMODE", /*lang=json,strict*/ """{"schemaVersion":1,"featureId":"siege-mode","enabledOverride":"Disabled","inheritGlobalRules":false,"rules":[],"ruleOverrides":[]}""")]
    public async Task UpsertConfiguration_SiegeModeServerOverride_ValidPayloadIsAccepted(string configurationNamespace, string configuration)
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var server = CreateTestGameServer();
        context.GameServers.Add(server);
        await context.SaveChangesAsync();
        var result = await ((IGameServerConfigurationsApi)CreateController(context))
            .UpsertConfiguration(server.GameServerId, configurationNamespace, new UpsertConfigurationDto { Configuration = configuration });

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        Assert.Single(context.GameServerConfigurations);
    }

    private GameServerConfigurationsController CreateController(
        PortalDbContext context,
        InMemoryGameServerSecretStore? secretStore = null)
    {
        secretStore ??= new InMemoryGameServerSecretStore();
        var secretProtector = new GameServerConfigurationSecretProtector(secretStore);
        var readService = new SecretResolvingConfigurationReadService(
            new ConfigurationReadService(context),
            secretProtector);
        return new GameServerConfigurationsController(
            context,
            readService,
            new NoOpRepositoryCacheInvalidator(),
            secretProtector);
    }

    private sealed class InMemoryGameServerSecretStore : IGameServerSecretStore
    {
        private readonly Dictionary<(Guid GameServerId, string SecretId), string> secrets = [];

        public Task<string> GetSecretAsync(
            Guid gameServerId,
            string secretId,
            string? secretVersion,
            CancellationToken cancellationToken) =>
            Task.FromResult(secrets[(gameServerId, secretId)]);

        public Task<string> SetSecretAsync(
            Guid gameServerId,
            string secretId,
            string secretValue,
            CancellationToken cancellationToken)
        {
            secrets[(gameServerId, secretId)] = secretValue;
            return Task.FromResult("testversion");
        }

        public string Get(Guid gameServerId, string secretId) => secrets[(gameServerId, secretId)];
    }

    private GameServer CreateTestGameServer(Guid? gameServerId = null)
    {
        return new GameServer
        {
            GameServerId = gameServerId ?? Guid.NewGuid(),
            Title = "Test Server",
            GameType = (int)GameType.CallOfDuty4,
            Hostname = "localhost",
            QueryPort = 28960,
            Deleted = false
        };
    }

    [Fact]
    public async Task GetConfigurations_ReturnsCollection()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var gs = CreateTestGameServer();
        context.GameServers.Add(gs);
        context.GameServerConfigurations.Add(new GameServerConfiguration
        {
            GameServerId = gs.GameServerId,
            Namespace = "ns1",
            Configuration = /*lang=json,strict*/ "{\"key\":\"value1\"}",
            LastModifiedUtc = DateTime.UtcNow
        });
        context.GameServerConfigurations.Add(new GameServerConfiguration
        {
            GameServerId = gs.GameServerId,
            Namespace = "ns2",
            Configuration = /*lang=json,strict*/ "{\"key\":\"value2\"}",
            LastModifiedUtc = DateTime.UtcNow
        });
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServerConfigurationsApi)controller;
        var result = await api.GetConfigurations(gs.GameServerId);

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        Assert.Equal(2, result.Result!.Data!.Items!.Count());
    }

    [Fact]
    public async Task GetConfigurations_EmptyDb_ReturnsEmpty()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var gs = CreateTestGameServer();
        context.GameServers.Add(gs);
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServerConfigurationsApi)controller;
        var result = await api.GetConfigurations(gs.GameServerId);

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        Assert.Empty(result.Result!.Data!.Items!);
    }

    [Fact]
    public async Task GetConfigurations_NonExistentServer_ReturnsNotFound()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var controller = CreateController(context);
        var api = (IGameServerConfigurationsApi)controller;
        var result = await api.GetConfigurations(Guid.NewGuid());

        Assert.Equal(HttpStatusCode.NotFound, result.StatusCode);
    }

    [Fact]
    public async Task GetConfigurations_FiltersToCorrectServer()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var gs1 = CreateTestGameServer();
        var gs2 = CreateTestGameServer();
        context.GameServers.AddRange(gs1, gs2);
        context.GameServerConfigurations.Add(new GameServerConfiguration
        {
            GameServerId = gs1.GameServerId,
            Namespace = "ns1",
            Configuration = "{}",
            LastModifiedUtc = DateTime.UtcNow
        });
        context.GameServerConfigurations.Add(new GameServerConfiguration
        {
            GameServerId = gs2.GameServerId,
            Namespace = "ns2",
            Configuration = "{}",
            LastModifiedUtc = DateTime.UtcNow
        });
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServerConfigurationsApi)controller;
        var result = await api.GetConfigurations(gs1.GameServerId);

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        Assert.Single(result.Result!.Data!.Items!);
    }

    [Fact]
    public async Task GetConfiguration_ExistingNamespace_ReturnsConfig()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var gs = CreateTestGameServer();
        context.GameServers.Add(gs);
        context.GameServerConfigurations.Add(new GameServerConfiguration
        {
            GameServerId = gs.GameServerId,
            Namespace = "test-ns",
            Configuration = /*lang=json,strict*/ "{\"setting\":true}",
            LastModifiedUtc = DateTime.UtcNow
        });
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServerConfigurationsApi)controller;
        var result = await api.GetConfiguration(gs.GameServerId, "test-ns");

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        Assert.Equal("test-ns", result.Result!.Data!.Namespace);
        Assert.Equal(/*lang=json,strict*/ "{\"setting\":true}", result.Result!.Data!.Configuration);
    }

    [Fact]
    public async Task GetConfiguration_NonExistent_ReturnsNotFound()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var controller = CreateController(context);
        var api = (IGameServerConfigurationsApi)controller;
        var result = await api.GetConfiguration(Guid.NewGuid(), "nonexistent");

        Assert.Equal(HttpStatusCode.NotFound, result.StatusCode);
    }

    [Fact]
    public async Task UpsertConfiguration_CreatesNew()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var gs = CreateTestGameServer();
        context.GameServers.Add(gs);
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServerConfigurationsApi)controller;

        var dto = new UpsertConfigurationDto { Configuration = /*lang=json,strict*/ "{\"new\":true}" };
        var result = await api.UpsertConfiguration(gs.GameServerId, "new-ns", dto);

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        var entity = context.GameServerConfigurations.Single();
        Assert.Equal(gs.GameServerId, entity.GameServerId);
        Assert.Equal("new-ns", entity.Namespace);
        Assert.Equal(/*lang=json,strict*/ "{\"new\":true}", entity.Configuration);
    }

    [Fact]
    public async Task UpsertConfiguration_UpdatesExisting()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var gs = CreateTestGameServer();
        context.GameServers.Add(gs);
        context.GameServerConfigurations.Add(new GameServerConfiguration
        {
            GameServerId = gs.GameServerId,
            Namespace = "existing-ns",
            Configuration = /*lang=json,strict*/ "{\"old\":true}",
            LastModifiedUtc = DateTime.UtcNow.AddDays(-1)
        });
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServerConfigurationsApi)controller;

        var dto = new UpsertConfigurationDto { Configuration = /*lang=json,strict*/ "{\"updated\":true}" };
        var result = await api.UpsertConfiguration(gs.GameServerId, "existing-ns", dto);

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        var entity = context.GameServerConfigurations.Single();
        Assert.Equal(/*lang=json,strict*/ "{\"updated\":true}", entity.Configuration);
    }

    [Fact]
    public async Task UpsertAndReadFtpConfiguration_StoresReferenceAndReturnsResolvedPassword()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var gameServer = CreateTestGameServer();
        context.GameServers.Add(gameServer);
        await context.SaveChangesAsync();

        var secretStore = new InMemoryGameServerSecretStore();
        var controller = CreateController(context, secretStore);
        var api = (IGameServerConfigurationsApi)controller;
        const string plaintextPassword = "file-transfer-secret";
        var dto = new UpsertConfigurationDto
        {
            Configuration = $$"""
                {
                    "schemaVersion": 1,
                    "hostname": "ftp.example.com",
                    "port": 21,
                    "username": "portal",
                    "password": "{{plaintextPassword}}"
                }
                """
        };

        var upsertResult = await api.UpsertConfiguration(gameServer.GameServerId, "ftp", dto);
        var persistedConfiguration = context.GameServerConfigurations.Single().Configuration;
        var readResult = await api.GetConfiguration(gameServer.GameServerId, "ftp");

        Assert.Equal(HttpStatusCode.OK, upsertResult.StatusCode);
        Assert.DoesNotContain(plaintextPassword, persistedConfiguration, StringComparison.Ordinal);
        Assert.Contains("@Portal.KeyVault(SecretId=ftp-password;Version=testversion)", persistedConfiguration, StringComparison.Ordinal);
        Assert.Equal(plaintextPassword, secretStore.Get(gameServer.GameServerId, "ftp-password"));
        Assert.Contains(plaintextPassword, readResult.Result!.Data!.Configuration, StringComparison.Ordinal);
        Assert.DoesNotContain("@Portal.KeyVault", readResult.Result.Data.Configuration, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UpsertConfiguration_WithInvalidCredentialReference_ReturnsBadRequest()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var gameServer = CreateTestGameServer();
        context.GameServers.Add(gameServer);
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServerConfigurationsApi)controller;
        var dto = new UpsertConfigurationDto
        {
            Configuration = /*lang=json,strict*/ """
                {
                    "schemaVersion": 1,
                    "hostname": "ftp.example.com",
                    "username": "portal",
                    "password": "@Portal.KeyVault(SecretId=unexpected-secret;Version=testversion)"
                }
                """
        };

        var result = await api.UpsertConfiguration(gameServer.GameServerId, "ftp", dto);

        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Empty(context.GameServerConfigurations);
    }

    [Fact]
    public async Task DeleteConfiguration_ExistingNamespace_RemovesConfig()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var gs = CreateTestGameServer();
        context.GameServers.Add(gs);
        context.GameServerConfigurations.Add(new GameServerConfiguration
        {
            GameServerId = gs.GameServerId,
            Namespace = "delete-ns",
            Configuration = "{}",
            LastModifiedUtc = DateTime.UtcNow
        });
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServerConfigurationsApi)controller;
        var result = await api.DeleteConfiguration(gs.GameServerId, "delete-ns");
        var repeatedResult = await api.DeleteConfiguration(gs.GameServerId, "delete-ns");

        Assert.Equal(HttpStatusCode.NoContent, result.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, repeatedResult.StatusCode);
        Assert.Empty(context.GameServerConfigurations);
    }

    [Fact]
    public async Task DeleteConfiguration_NonExistent_ReturnsNoContent()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var controller = CreateController(context);
        var api = (IGameServerConfigurationsApi)controller;
        var result = await api.DeleteConfiguration(Guid.NewGuid(), "nonexistent");

        Assert.Equal(HttpStatusCode.NoContent, result.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public async Task DeleteConfiguration_InvalidNamespace_ReturnsBadRequest(string invalidNamespace)
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var controller = CreateController(context);
        var api = (IGameServerConfigurationsApi)controller;

        var result = await api.DeleteConfiguration(Guid.NewGuid(), invalidNamespace);

        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
    }

    [Fact]
    public async Task DeleteConfiguration_NamespaceTooLong_ReturnsBadRequest()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var controller = CreateController(context);
        var api = (IGameServerConfigurationsApi)controller;

        var tooLongNamespace = new string('n', 129);
        var result = await api.DeleteConfiguration(Guid.NewGuid(), tooLongNamespace);

        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
    }

    [Fact]
    public async Task UpsertConfiguration_NonExistentServer_ReturnsNotFound()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var controller = CreateController(context);
        var api = (IGameServerConfigurationsApi)controller;

        var dto = new UpsertConfigurationDto { Configuration = "{}" };
        var result = await api.UpsertConfiguration(Guid.NewGuid(), "ns", dto);

        Assert.Equal(HttpStatusCode.NotFound, result.StatusCode);
    }

    [Fact]
    public async Task UpsertConfiguration_InvalidJson_ReturnsBadRequest()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var gs = CreateTestGameServer();
        context.GameServers.Add(gs);
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServerConfigurationsApi)controller;

        var dto = new UpsertConfigurationDto { Configuration = "not-json" };
        var result = await api.UpsertConfiguration(gs.GameServerId, "ns", dto);

        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
    }

    [Fact]
    public async Task UpsertConfiguration_KnownNamespace_UnsupportedSchemaVersion_ReturnsBadRequest()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var gs = CreateTestGameServer();
        context.GameServers.Add(gs);
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServerConfigurationsApi)controller;

        var dto = new UpsertConfigurationDto { Configuration = /*lang=json,strict*/ "{\"schemaVersion\":999}" };
        var result = await api.UpsertConfiguration(gs.GameServerId, "agent", dto);

        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Empty(context.GameServerConfigurations);
    }

    [Fact]
    public async Task UpsertConfiguration_KnownNamespace_LegacySchemaVersion_Accepts()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var gs = CreateTestGameServer();
        context.GameServers.Add(gs);
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServerConfigurationsApi)controller;

        var dto = new UpsertConfigurationDto { Configuration = /*lang=json,strict*/ "{\"schemaVersion\":0,\"pollIntervalMs\":1000}" };
        var result = await api.UpsertConfiguration(gs.GameServerId, "agent", dto);

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        Assert.Single(context.GameServerConfigurations);
    }

    [Fact]
    public async Task UpsertConfiguration_VpnProtectionNamespace_ValidOverride_ReturnsOk()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var gs = CreateTestGameServer();
        context.GameServers.Add(gs);
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServerConfigurationsApi)controller;
        var dto = new UpsertConfigurationDto
        {
            Configuration = /*lang=json,strict*/ "{\"schemaVersion\":1,\"featureId\":\"vpn-protection\",\"enabledOverride\":\"Inherit\",\"inheritGlobalRules\":true,\"rules\":[],\"ruleOverrides\":[{\"ruleId\":\"vpn\",\"actions\":[{\"id\":\"kick\",\"typeId\":\"player.kick\",\"parameters\":{\"reason\":\"test\"}}]}]}"
        };

        var result = await api.UpsertConfiguration(gs.GameServerId, "vpnProtection", dto);

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        Assert.Single(context.GameServerConfigurations);
    }

    [Theory]
    [InlineData(/*lang=json,strict*/ """{"schemaVersion":1,"featureId":"chat-moderation","ruleOverrides":[{"ruleId":"rule","condition":{"conditionId":"chat.banned-words","parameters":{"policy":{"matcherVersion":"literal-v1","entries":[]}}}}]}""", true)]
    [InlineData(/*lang=json,strict*/ """{"schemaVersion":1,"featureId":"chat-moderation","ruleOverrides":[{"ruleId":"rule","condition":{"conditionId":"chat.banned-words","parameters":{"policy":null}}}]}""", false)]
    public async Task UpsertConfiguration_ChatModerationRules_ValidatesReplacementCondition(string json, bool valid)
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var gs = CreateTestGameServer();
        context.GameServers.Add(gs);
        await context.SaveChangesAsync();
        var api = (IGameServerConfigurationsApi)CreateController(context);

        var result = await api.UpsertConfiguration(gs.GameServerId, "chatModerationRules", new() { Configuration = json });

        Assert.Equal(valid ? HttpStatusCode.OK : HttpStatusCode.BadRequest, result.StatusCode);
    }

    [Fact]
    public async Task UpsertConfiguration_KnownNamespace_NullPayload_ReturnsBadRequest()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var gs = CreateTestGameServer();
        context.GameServers.Add(gs);
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServerConfigurationsApi)controller;

        var dto = new UpsertConfigurationDto { Configuration = "null" };
        var result = await api.UpsertConfiguration(gs.GameServerId, "agent", dto);

        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Empty(context.GameServerConfigurations);
    }

    [Fact]
    public async Task UpsertConfiguration_NonExistentServer_InvalidKnownNamespacePayload_ReturnsNotFound()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var controller = CreateController(context);
        var api = (IGameServerConfigurationsApi)controller;

        var dto = new UpsertConfigurationDto { Configuration = /*lang=json,strict*/ "{\"schemaVersion\":999}" };
        var result = await api.UpsertConfiguration(Guid.NewGuid(), "agent", dto);

        Assert.Equal(HttpStatusCode.NotFound, result.StatusCode);
    }

    [Fact]
    public async Task UpsertConfiguration_EmptyNamespace_ReturnsBadRequest()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var gs = CreateTestGameServer();
        context.GameServers.Add(gs);
        await context.SaveChangesAsync();

        var controller = CreateController(context);
        var api = (IGameServerConfigurationsApi)controller;

        var dto = new UpsertConfigurationDto { Configuration = "{}" };
        var result = await api.UpsertConfiguration(gs.GameServerId, "", dto);

        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
    }
}
