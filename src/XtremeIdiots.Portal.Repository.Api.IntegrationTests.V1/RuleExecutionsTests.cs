using System.Net;
using System.Net.Http.Json;
using Newtonsoft.Json.Linq;
using XtremeIdiots.Portal.Repository.Abstractions.Constants.V1;
using XtremeIdiots.Portal.Repository.Abstractions.Models.V1.RulesEngine;
using XtremeIdiots.Portal.Repository.DataLib;

namespace XtremeIdiots.Portal.Repository.Api.IntegrationTests.V1;

[Trait("Category", "Integration")]
public sealed class RuleExecutionsTests(CustomWebApplicationFactory factory) : IClassFixture<CustomWebApplicationFactory>
{
    [Fact]
    public async Task StaleProgressReturnsExplicitConflictEnvelope()
    {
        var serverId = Guid.NewGuid();
        var executionId = Guid.NewGuid();
        factory.SeedDatabase(context =>
        {
            context.GameServers.Add(new GameServer
            {
                GameServerId = serverId,
                Title = "Test",
                Hostname = "localhost",
                GameType = (int)GameType.CallOfDuty4
            });
            context.RuleFeatureExecutions.Add(new RuleFeatureExecution
            {
                ExecutionId = executionId,
                GameServerId = serverId,
                ConnectionId = Guid.NewGuid(),
                TriggerOccurrenceId = Guid.NewGuid(),
                GameType = (int)GameType.CallOfDuty4,
                FeatureId = "vpn-protection",
                RuleSetRevision = "revision",
                FrozenRulesJson = "{}",
                TriggerJson = "{}",
                State = "Evaluating",
                Version = 2,
                CreatedAtUtc = DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow
            });
            context.SaveChanges();
        });
        using var client = factory.CreateClient();

        using var response = await client.PutAsJsonAsync(
            $"/v1.0/game-servers/{serverId}/rule-executions/{executionId}/progress",
            new UpdateRuleFeatureExecutionProgressDto { ExpectedVersion = 1, State = RuleFeatureExecutionState.Completed });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var error = Assert.Single(JObject.Parse(await response.Content.ReadAsStringAsync())["errors"]!);
        Assert.Equal(ApiErrorCodes.RuleExecutionStaleVersion, error["code"]!.Value<string>());
    }

    [Fact]
    public async Task StartingWelcomeWithIpResolvedTriggerReturnsValidationEnvelope()
    {
        var serverId = Guid.NewGuid();
        var request = new StartRuleFeatureExecutionDto
        {
            FeatureId = "welcome-messages",
            RuleSetRevision = "revision",
            FrozenRulesJson = "{}",
            Trigger = new()
            {
                ObservationId = Guid.NewGuid(),
                TriggerId = "player.ip-resolved",
                TriggerOccurrenceId = Guid.NewGuid(),
                OccurredAtUtc = DateTimeOffset.UtcNow,
                GameServerId = serverId,
                GameType = GameType.CallOfDuty4,
                ConnectionId = Guid.NewGuid(),
                PlayerGuid = "private-player-marker",
                Runtime = new()
                {
                    Id = "server-agent",
                    Version = "1.0",
                    IdentityModel = RuleRuntimeIdentityModel.AgentObservedConnection,
                    InstanceId = Guid.NewGuid(),
                    StartedAtUtc = DateTimeOffset.UtcNow.AddMinutes(-1)
                }
            }
        };
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync($"/v1.0/game-servers/{serverId}/rule-executions", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        var error = Assert.Single(JObject.Parse(body)["errors"]!);
        Assert.Equal(ApiErrorCodes.InvalidRequest, error["code"]!.Value<string>());
        Assert.Equal("The welcome-messages feature requires the player.connected trigger.", error["message"]!.Value<string>());
        Assert.DoesNotContain("private-player-marker", body);
    }
}
