using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using MX.Api.Client;
using MX.Api.Client.Auth;
using RestSharp;
using XtremeIdiots.Portal.Repository.Abstractions.Models.V1.SiegeMode;
using XtremeIdiots.Portal.Repository.Api.Client.V1;

namespace XtremeIdiots.Portal.Repository.Api.Client.Tests.V1;

public sealed class SiegeModeClientTests
{
    [Fact]
    public async Task CurrentSessions_PreservesScopeCancellationAndCollectionResponse()
    {
        var serverId = Guid.NewGuid();
        var rest = new CapturingRestClientService
        {
            Response = new RestResponse
            {
                StatusCode = HttpStatusCode.OK,
                Content = $$$"""{"data":{"items":[{"sessionId":"{{{Guid.NewGuid()}}}","gameServerId":"{{{serverId}}}","mode":"DryRun","actionCount":7}]}}"""
            }
        };
        var api = CreateApi(rest);
        var request = new CurrentSiegeSessionsQueryDto { GameServerIds = [serverId] };
        using var cancellation = new CancellationTokenSource();

        var result = await api.GetCurrentSessions(request, cancellation.Token);

        Assert.True(result.IsSuccess);
        var item = Assert.Single(result.Result!.Data!.Items!);
        Assert.Equal(serverId, item.GameServerId);
        Assert.Equal(SiegeSessionMode.DryRun, item.Mode);
        Assert.Equal(7, item.ActionCount);
        Assert.Equal("v1/siege-sessions/current", rest.Request!.Resource);
        Assert.Equal(Method.Post, rest.Request.Method);
        Assert.Same(request, rest.Request.Parameters.Single(p => p.Type == ParameterType.RequestBody).Value);
        Assert.Equal(cancellation.Token, rest.CancellationToken);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task CurrentSessions_DoesNotTurnFailuresIntoEmptySuccess(HttpStatusCode status)
    {
        var rest = new CapturingRestClientService { Response = new RestResponse { StatusCode = status, Content = "{}" } };
        var error = await Assert.ThrowsAsync<ApiHttpRequestException>(() =>
            CreateApi(rest).GetCurrentSessions(new() { GameServerIds = [Guid.NewGuid()] }));
        Assert.Equal(status, error.StatusCode);
    }

    private static SiegeModeApi CreateApi(CapturingRestClientService rest) =>
        new(NullLogger<BaseApi<RepositoryApiClientOptions>>.Instance, new FakeTokenProvider(), rest,
            new RepositoryApiClientOptions { BaseUrl = "https://example.test", MaxRetryCount = 1 });

    private sealed class CapturingRestClientService : IRestClientService
    {
        public RestResponse Response { get; init; } = new();
        public RestRequest? Request { get; private set; }
        public CancellationToken CancellationToken { get; private set; }

        public Task<RestResponse> ExecuteAsync(string baseUrl, RestRequest request, CancellationToken cancellationToken = default)
        {
            Request = request;
            CancellationToken = cancellationToken;
            return Task.FromResult(Response);
        }

        public Task<RestResponse> ExecuteWithNamedOptionsAsync(string optionsName, RestRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public void Dispose() { }
    }

    private sealed class FakeTokenProvider : IApiTokenProvider
    {
        public Task<string> GetAccessTokenAsync(string audience, CancellationToken cancellationToken = default) =>
            Task.FromResult("token");
    }
}
