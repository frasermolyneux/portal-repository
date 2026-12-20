using System.Net;
using System.Net.Http.Json;
using MX.Api.Abstractions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using XtremeIdiots.Portal.Repository.Abstractions.Models.V1.Playtime;
using XtremeIdiots.Portal.Repository.DataLib;

namespace XtremeIdiots.Portal.Repository.Api.IntegrationTests.V1;

[Trait("Category", "Integration")]
public class CurrentPlayerSessionsTests(CustomWebApplicationFactory factory) : IClassFixture<CustomWebApplicationFactory>
{
    [Fact]
    public async Task Leaderboard_ReturnsVersionedEnvelopeAndValidatesLimit()
    {
        var playerId = Guid.NewGuid();
        var serverId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var start = DateTime.UtcNow.AddMinutes(-5);
        factory.SeedDatabase(db =>
        {
            db.Players.Add(new Player { PlayerId = playerId, Username = "Leaderboard player" });
            db.GameServers.Add(new GameServer { GameServerId = serverId, Title = "Server", Hostname = "localhost", BanFileRootPath = "/" });
            db.PlayerSessions.Add(new PlayerSession
            {
                SessionId = sessionId,
                PlayerId = playerId,
                ServerId = serverId,
                IsBot = false,
                StartUtc = start,
                LastConfirmedUtc = start.AddSeconds(73)
            });
            db.PlayerSessionMapSegments.Add(new PlayerSessionMapSegment
            {
                SegmentId = Guid.NewGuid(),
                SessionId = sessionId,
                StartUtc = start,
                EndUtc = start.AddSeconds(73)
            });
            db.SaveChanges();
        });
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/v1.0/playtime/leaderboard?take=1");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var content = await response.Content.ReadAsStringAsync();
        var envelope = JsonConvert.DeserializeObject<ApiResponse<PlaytimeLeaderboardDto>>(content);
        var entry = Assert.Single(envelope!.Data!.Entries);
        Assert.Equal(playerId, entry.PlayerId);
        Assert.Equal(73, entry.MeasuredSeconds);
        Assert.Equal("unknown", envelope.Data.TrackingCoverage);
        using var invalid = await client.GetAsync("/v1.0/playtime/leaderboard?take=0");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Fact]
    public async Task Batch_ReturnsObservedDurationInApiEnvelope()
    {
        var playerId = Guid.NewGuid();
        var serverId = Guid.NewGuid();
        var start = DateTime.UtcNow.AddMinutes(-5);
        factory.SeedDatabase(db =>
        {
            db.Players.Add(new Player { PlayerId = playerId, Username = "Player" });
            db.GameServers.Add(new GameServer { GameServerId = serverId, Title = "Server", Hostname = "localhost", BanFileRootPath = "/" });
            db.PlayerSessions.Add(new PlayerSession
            {
                SessionId = Guid.NewGuid(),
                PlayerId = playerId,
                ServerId = serverId,
                StartUtc = start,
                LastConfirmedUtc = start.AddSeconds(73)
            });
            db.SaveChanges();
        });
        using var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync($"/v1.0/servers/{serverId}/playtime/current-sessions:batch",
            new { playerIds = new[] { playerId } });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var content = await response.Content.ReadAsStringAsync();
        Assert.Equal("Found", JObject.Parse(content)["data"]![0]!["status"]!.Value<string>());
        var envelope = JsonConvert.DeserializeObject<ApiResponse<IReadOnlyList<CurrentPlayerSessionResultDto>>>(content);
        var item = Assert.Single(envelope!.Data!);
        Assert.Equal(CurrentPlayerSessionStatus.Found, item.Status);
        Assert.Equal(73, item.Session!.ObservedSeconds);
    }

    [Fact]
    public async Task OpenApi_DescribesResponseEnvelope()
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/openapi/v1.0.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var document = JObject.Parse(await response.Content.ReadAsStringAsync());
        var leaderboardSchema = document["paths"]!["/playtime/leaderboard"]!["get"]!
            ["responses"]!["200"]!["content"]!["application/json"]!["schema"]!;
        var leaderboardReference = leaderboardSchema["$ref"]!.Value<string>()!;
        var leaderboardEnvelope = document["components"]!["schemas"]![leaderboardReference.Split('/').Last()]!;
        var leaderboardDataSchema = leaderboardEnvelope["properties"]!["data"]!;
        var leaderboardDataReference = leaderboardDataSchema["$ref"]?.Value<string>()
            ?? leaderboardDataSchema["oneOf"]?.Children<JObject>()
                .Select(option => option["$ref"]?.Value<string>())
                .FirstOrDefault(reference => reference is not null);
        var leaderboardData = leaderboardDataReference is null
            ? leaderboardDataSchema
            : document["components"]!["schemas"]![leaderboardDataReference.Split('/').Last()]!;
        Assert.NotNull(leaderboardData["properties"]?["entries"]);
        var schema = document["paths"]!["/servers/{serverId}/playtime/current-sessions:batch"]!["post"]!
            ["responses"]!["200"]!["content"]!["application/json"]!["schema"]!;
        var reference = schema["$ref"]!.Value<string>()!;
        var envelope = document["components"]!["schemas"]![reference.Split('/').Last()]!;
        Assert.NotNull(envelope["properties"]!["data"]);
        Assert.NotEqual("array", envelope["type"]?.Value<string>());
        var itemReference = envelope["properties"]!["data"]!["items"]!["$ref"]!.Value<string>()!;
        var item = document["components"]!["schemas"]![itemReference.Split('/').Last()]!;
        var status = item["properties"]!["status"]!;
        if (status["$ref"] is not null)
        {
            status = document["components"]!["schemas"]![status["$ref"]!.Value<string>()!.Split('/').Last()]!;
        }
        Assert.Equal(new[] { "Found", "Unavailable", "Ambiguous" }, status["enum"]!.Values<string>());
    }
}
