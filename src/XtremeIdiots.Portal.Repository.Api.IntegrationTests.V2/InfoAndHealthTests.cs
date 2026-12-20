using System.Net;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace XtremeIdiots.Portal.Repository.Api.IntegrationTests.V2;

[Trait("Category", "Integration")]
public class InfoAndHealthTests : IClassFixture<CustomWebApplicationFactory>, IAsyncLifetime
{
    private readonly CustomWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public InfoAndHealthTests(CustomWebApplicationFactory factory)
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
    public async Task GetInfo_ReturnsOkWithVersionInfo()
    {
        var response = await _client.GetAsync("/v2.0/info");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        Assert.False(string.IsNullOrWhiteSpace(content));

        var info = JsonConvert.DeserializeObject<dynamic>(content);
        Assert.NotNull(info);
    }

    [Fact]
    public async Task GetOpenApi_ReturnsImportableSpec()
    {
        using var response = await _client.GetAsync("/openapi/v2.0.json");
        var content = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, content);

        var document = JObject.Parse(content);
        Assert.StartsWith("3.0.", document["openapi"]!.Value<string>()!);
        Assert.NotEmpty((JObject)document["paths"]!);
        if (document["components"]?["schemas"] is JObject schemas)
        {
            Assert.All(schemas.Properties(), schema => Assert.Matches("^[a-zA-Z0-9._-]+$", schema.Name));
        }
    }

    [Fact]
    public async Task GetHealthReady_ReturnsResponse()
    {
        var response = await _client.GetAsync("/v2.0/health/ready");

        Assert.True(
            response.StatusCode == HttpStatusCode.OK || response.StatusCode == HttpStatusCode.ServiceUnavailable,
            $"Expected OK or ServiceUnavailable but got {response.StatusCode}");
    }

    [Fact]
    public async Task GetHealthLive_ReturnsOk()
    {
        var response = await _client.GetAsync("/v2.0/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Root_ReturnsOk()
    {
        var response = await _client.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
