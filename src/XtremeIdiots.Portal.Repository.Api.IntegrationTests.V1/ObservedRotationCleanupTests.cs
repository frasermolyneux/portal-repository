using System.Net;

using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

using Moq;

using MX.Api.Abstractions;
using MX.Api.Client;
using MX.Api.Client.Auth;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using RestSharp;

using XtremeIdiots.Portal.Repository.Abstractions.Constants.V1;
using XtremeIdiots.Portal.Repository.Api.Client.V1;

namespace XtremeIdiots.Portal.Repository.Api.IntegrationTests.V1;

[Trait("Category", "Integration")]
public class ObservedRotationCleanupTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory factory;

    public ObservedRotationCleanupTests(CustomWebApplicationFactory factory) => this.factory = factory;

    [Fact]
    public async Task Cleanup_OpenApiAdvertisesSuccessEnvelope()
    {
        using var httpClient = factory.CreateClient();
        using var response = await httpClient.GetAsync("/openapi/v1.0.json");
        response.EnsureSuccessStatusCode();
        var document = JObject.Parse(await response.Content.ReadAsStringAsync());

        var schema = document["paths"]!["/map-rotations/observed/unassigned"]!["delete"]!
            ["responses"]!["200"]!["content"]!["application/json"]!["schema"];

        Assert.Equal("#/components/schemas/ApiResponse", schema!["$ref"]!.Value<string>());
    }

    [Fact]
    public async Task Cleanup_DoesNotReportSuccessWhenPersistenceFails()
    {
        await using var failingFactory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddDbContext<DataLib.PortalDbContext>(options =>
                    options.AddInterceptors(new FailingSaveChangesInterceptor()))));
        using var httpClient = failingFactory.CreateClient();
        using var transport = new HostedRestClientService(httpClient);
        var api = new MapRotationsApi(NullLogger<BaseApi<RepositoryApiClientOptions>>.Instance,
            Mock.Of<IApiTokenProvider>(), transport,
            new RepositoryApiClientOptions { BaseUrl = httpClient.BaseAddress!.ToString(), MaxRetryCount = 1 });

        var exception = await Assert.ThrowsAsync<ApiHttpRequestException>(
            () => api.CleanupUnassignedObservedRotations());

        Assert.Equal(HttpStatusCode.InternalServerError, exception.StatusCode);
        Assert.Equal(HttpStatusCode.InternalServerError, transport.Response?.StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cleanup_ReturnsSuccessEnvelopeToTypedClient_IncludingNoOp(bool seedUnassignedRotation)
    {
        var rotationId = Guid.NewGuid();
        if (seedUnassignedRotation)
        {
            factory.SeedDatabase(context =>
            {
                context.MapRotations.Add(new()
                {
                    MapRotationId = rotationId,
                    Source = (int)RotationSource.ServerObserved,
                    GameType = (int)GameType.CallOfDuty4,
                    Title = "Unassigned observed rotation",
                    GameMode = "",
                    Version = 1
                });
                context.SaveChanges();
            });
        }

        using var httpClient = factory.CreateClient();
        using var transport = new HostedRestClientService(httpClient);
        var api = new MapRotationsApi(NullLogger<BaseApi<RepositoryApiClientOptions>>.Instance,
            Mock.Of<IApiTokenProvider>(), transport,
            new RepositoryApiClientOptions { BaseUrl = httpClient.BaseAddress!.ToString(), MaxRetryCount = 1 });

        var result = await api.CleanupUnassignedObservedRotations();

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Result);
        Assert.Null(result.Result.Errors);
        var response = Assert.IsType<RestResponse>(transport.Response);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.ContentType);
        Assert.False(string.IsNullOrWhiteSpace(response.Content));
        var envelope = JsonConvert.DeserializeObject<ApiResponse>(response.Content!);
        Assert.NotNull(envelope);
        Assert.Null(envelope.Errors);
        factory.SeedDatabase(context => Assert.False(context.MapRotations.Any(r => r.MapRotationId == rotationId)));
    }

    private sealed class HostedRestClientService(HttpClient httpClient) : IRestClientService, IDisposable
    {
        private readonly RestClient client = new(httpClient, disposeHttpClient: false);
        public RestResponse? Response { get; private set; }

        public async Task<RestResponse> ExecuteAsync(string baseUrl, RestRequest request, CancellationToken cancellationToken = default)
        {
            Response = await client.ExecuteAsync(request, cancellationToken);
            return Response;
        }

        public Task<RestResponse> ExecuteWithNamedOptionsAsync(string optionsName, RestRequest request, CancellationToken cancellationToken = default)
            => ExecuteAsync(httpClient.BaseAddress!.ToString(), request, cancellationToken);

        public void Dispose() => client.Dispose();
    }

    private sealed class FailingSaveChangesInterceptor : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Injected cleanup persistence failure.");
    }
}
