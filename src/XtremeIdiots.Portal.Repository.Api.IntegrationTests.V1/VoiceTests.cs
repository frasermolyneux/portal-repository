using System.Net;
using Newtonsoft.Json.Linq;
using XtremeIdiots.Portal.Repository.Abstractions.Constants.V1;
using XtremeIdiots.Portal.Repository.Abstractions.Models.V1.Voice;
using XtremeIdiots.Portal.Repository.DataLib;

namespace XtremeIdiots.Portal.Repository.Api.IntegrationTests.V1;

[Trait("Category", "Integration")]
public sealed class VoiceTests(CustomWebApplicationFactory factory) : IClassFixture<CustomWebApplicationFactory>
{
    [Fact]
    public async Task VoiceReadsUseVersionedEnvelopesAndVersionFreeOpenApi()
    {
        var server = Guid.NewGuid();
        factory.SeedDatabase(db =>
        {
            db.GameServers.Add(new GameServer
            {
                GameServerId = server,
                Title = "Voice",
                Hostname = "localhost",
                BanFileRootPath = "/",
                GameType = (int)GameType.TeamSpeak3
            });
            db.SaveChanges();
        });
        using var client = factory.CreateClient();
        using var response = await client.GetAsync($"/v1.0/voice-servers/{server}/public-snapshot");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var envelope = JObject.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Unknown", envelope["data"]!["state"]!.Value<string>());
        Assert.Equal(server, envelope["data"]!["serverId"]!.ToObject<Guid>());
        using var schemaResponse = await client.GetAsync("/openapi/v1.0.json");
        Assert.Equal(HttpStatusCode.OK, schemaResponse.StatusCode);
        var schema = JObject.Parse(await schemaResponse.Content.ReadAsStringAsync());
        var responseSchema = schema["paths"]!["/voice-servers/{serverId}/public-snapshot"]!["get"]!
            ["responses"]!["200"]!["content"]!["application/json"]!["schema"]!;
        var reference = responseSchema["$ref"]!.Value<string>()!;
        Assert.NotNull(schema["components"]!["schemas"]![reference.Split('/').Last()]!["properties"]!["data"]);
        Assert.NotNull(schema["paths"]!["/voice-profiles/{voiceIdentityId}/sessions"]);
        Assert.NotNull(schema["paths"]!["/voice-profiles"]!["get"]);
        using var listResponse = await client.GetAsync("/v1.0/voice-profiles?order=NicknameAsc&takeEntries=5");
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var list = JObject.Parse(await listResponse.Content.ReadAsStringAsync());
        Assert.NotNull(list["data"]!["items"]);
        Assert.NotNull(list["pagination"]!["totalCount"]);
        Assert.Null(schema["paths"]!["/v1.0/voice-servers/{serverId}/public-snapshot"]);
    }
}
