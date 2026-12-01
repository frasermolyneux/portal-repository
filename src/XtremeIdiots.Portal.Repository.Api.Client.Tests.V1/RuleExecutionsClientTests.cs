using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using MX.Api.Client;
using MX.Api.Client.Auth;
using RestSharp;
using XtremeIdiots.Portal.Repository.Abstractions.Constants.V1;
using XtremeIdiots.Portal.Repository.Abstractions.Models.V1.RulesEngine;
using XtremeIdiots.Portal.Repository.Api.Client.V1;

namespace XtremeIdiots.Portal.Repository.Api.Client.Tests.V1;

public sealed class RuleExecutionsClientTests
{
    private const string StaleProgressResponse = /*lang=json,strict*/ """
        {"errors":[{"code":"RULE_EXECUTION_STALE_VERSION","message":"ExpectedVersion does not match."}]}
        """;

    [Fact]
    public async Task UpdateProgress_DoesNotRetryExplicitStaleVersionAndPreservesConflictException()
    {
        var rest = new CapturingRestClientService(
            new RestResponse { StatusCode = HttpStatusCode.Conflict, Content = StaleProgressResponse });
        var api = CreateApi(rest);
        var serverId = Guid.NewGuid();
        var executionId = Guid.NewGuid();
        var request = new UpdateRuleFeatureExecutionProgressDto { ExpectedVersion = 1 };
        using var cancellation = new CancellationTokenSource();

        var failure = await Assert.ThrowsAsync<ApiHttpRequestException>(() =>
            api.UpdateProgress(serverId, executionId, request, cancellation.Token));

        Assert.Equal(HttpStatusCode.Conflict, failure.StatusCode);
        Assert.Equal(ApiErrorCodes.RuleExecutionStaleVersion, Assert.Single(failure.ErrorResponse!.Errors!).Code);
        Assert.Equal(1, rest.CallCount);
        Assert.Equal($"v1/game-servers/{serverId}/rule-executions/{executionId}/progress", rest.LastResource);
        Assert.Equal(Method.Put, rest.LastMethod);
        Assert.Same(request, rest.LastBody);
        Assert.Equal(cancellation.Token, rest.LastCancellationToken);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("{}")]
    [InlineData(/*lang=json,strict*/ """{"errors":[{"code":"LOCK_CONTENTION"}]}""")]
    [InlineData(/*lang=json,strict*/ """{"errors":[{"code":"UNKNOWN_CONFLICT"}]}""")]
    [InlineData(/*lang=json,strict*/ """{"errors":[{"code":"rule_execution_stale_version"}]}""")]
    [InlineData(/*lang=json,strict*/ """{"errors":{"code":"RULE_EXECUTION_STALE_VERSION"}}""")]
    [InlineData(/*lang=json,strict*/ """{"errors":[{"code":409}]}""")]
    [InlineData(/*lang=json,strict*/ """{"errors":[{"code":"RULE_EXECUTION_STALE_VERSION"},{"code":"LOCK_CONTENTION"}]}""")]
    [InlineData(/*lang=json,strict*/ """{"errors":[],"errors":[{"code":"RULE_EXECUTION_STALE_VERSION"}]}""")]
    public async Task UpdateProgress_RetriesUnclassifiedConflicts(string? content)
    {
        var rest = new CapturingRestClientService(
            new RestResponse { StatusCode = HttpStatusCode.Conflict, Content = content },
            new RestResponse { StatusCode = HttpStatusCode.OK, Content = "{}" });

        var result = await CreateApi(rest).UpdateProgress(Guid.NewGuid(), Guid.NewGuid(), new());

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        Assert.Equal(2, rest.CallCount);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task UpdateProgress_PreservesTransientRetriesEvenWithStaleCode(HttpStatusCode status)
    {
        var rest = new CapturingRestClientService(
            new RestResponse { StatusCode = status, Content = StaleProgressResponse },
            new RestResponse { StatusCode = HttpStatusCode.OK, Content = "{}" });

        var result = await CreateApi(rest).UpdateProgress(Guid.NewGuid(), Guid.NewGuid(), new());

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        Assert.Equal(2, rest.CallCount);
    }

    [Fact]
    public async Task UpdateProgress_RetryVetoDoesNotAffectOtherOperationsOnSameClient()
    {
        var rest = new CapturingRestClientService(
            new RestResponse { StatusCode = HttpStatusCode.Conflict, Content = StaleProgressResponse },
            new RestResponse { StatusCode = HttpStatusCode.Conflict, Content = StaleProgressResponse },
            new RestResponse { StatusCode = HttpStatusCode.Created, Content = "{}" });
        var api = CreateApi(rest);

        await Assert.ThrowsAsync<ApiHttpRequestException>(() =>
            api.UpdateProgress(Guid.NewGuid(), Guid.NewGuid(), new()));
        var result = await api.StartExecution(Guid.NewGuid(), new());

        Assert.Equal(HttpStatusCode.Created, result.StatusCode);
        Assert.Equal(3, rest.CallCount);
    }

    private static RuleExecutionsApi CreateApi(IRestClientService rest) =>
        new(NullLogger<BaseApi<RepositoryApiClientOptions>>.Instance,
            new FakeTokenProvider(), rest, new RepositoryApiClientOptions { BaseUrl = "https://example.test", MaxRetryCount = 1 });

    [Fact]
    public async Task OccurrenceOperationsUseVersionedRoutesAndPreserveRequests()
    {
        var rest = new CapturingRestClientService();
        var api = new RuleExecutionsApi(
            NullLogger<BaseApi<RepositoryApiClientOptions>>.Instance,
            new FakeTokenProvider(), rest, new RepositoryApiClientOptions { BaseUrl = "https://example.test", MaxRetryCount = 1 });
        var server = Guid.NewGuid();
        var occurrence = Guid.NewGuid();
        var effect = new string('a', 64);
        var root = $"v1/game-servers/{server}/chat-occurrences/{occurrence}/effects";

        var claim = new ClaimRuleOccurrenceEffectDto { LogicalEffectId = effect };
        await api.ClaimOccurrenceEffect(server, occurrence, claim);
        Assert.Equal(root, rest.LastResource);
        Assert.Equal(Method.Post, rest.LastMethod);
        Assert.Same(claim, rest.LastBody);

        var record = new EnsureRuleOccurrenceAdminActionDto();
        await api.EnsureOccurrenceAdminAction(server, occurrence, effect, record);
        Assert.Equal($"{root}/{effect}/admin-action", rest.LastResource);
        Assert.Equal(Method.Put, rest.LastMethod);
        Assert.Same(record, rest.LastBody);

        var outcome = new UpdateRuleOccurrenceEffectOutcomeDto { Outcome = RuleOccurrenceEffectOutcome.OutcomeUnknown };
        await api.UpdateOccurrenceEffectOutcome(server, occurrence, effect, outcome);
        Assert.Equal($"{root}/{effect}/outcome", rest.LastResource);
        Assert.Equal(Method.Put, rest.LastMethod);
        Assert.Same(outcome, rest.LastBody);

        await api.SearchRuleExecutionAudit(new RuleExecutionAuditQueryDto { GameServerId = server, TriggerOccurrenceId = occurrence });
        Assert.Equal("v1/rule-executions/audit", rest.LastResource);
        Assert.Equal(Method.Get, rest.LastMethod);
        Assert.Equal(occurrence.ToString(), rest.Query["triggerOccurrenceId"]);

        var evaluation = new CreateRuleChatEvaluationDto();
        await api.CreateChatEvaluation(server, evaluation);
        Assert.Equal($"v1/game-servers/{server}/chat-evaluations", rest.LastResource);
        Assert.Equal(Method.Post, rest.LastMethod);
        Assert.Same(evaluation, rest.LastBody);

        await api.SearchChatEvaluations(new RuleChatEvaluationQueryDto { PlayerId = server, OccurrenceId = occurrence });
        Assert.Equal("v1/chat-evaluations", rest.LastResource);
        Assert.Equal(Method.Get, rest.LastMethod);
        Assert.Equal(server.ToString(), rest.Query["playerId"]);
        Assert.Equal(occurrence.ToString(), rest.Query["occurrenceId"]);
        Assert.False(rest.Query.ContainsKey("gameServerId"));

        await api.GetOccurrenceEffects(server, occurrence);
        Assert.Equal(root, rest.LastResource);
        Assert.Equal(Method.Get, rest.LastMethod);
    }

    private sealed class CapturingRestClientService(params RestResponse[] responses) : IRestClientService
    {
        public int CallCount { get; private set; }
        public CancellationToken LastCancellationToken { get; private set; }
        public string LastResource { get; private set; } = string.Empty;
        public Method LastMethod { get; private set; }
        public object? LastBody { get; private set; }
        public Dictionary<string, string> Query { get; private set; } = [];

        public Task<RestResponse> ExecuteAsync(string baseUrl, RestRequest request, CancellationToken cancellationToken = default)
        {
            CallCount++;
            LastCancellationToken = cancellationToken;
            LastResource = request.Resource;
            LastMethod = request.Method;
            LastBody = request.Parameters.FirstOrDefault(parameter => parameter.Type == ParameterType.RequestBody)?.Value;
            Query = request.Parameters.Where(parameter => parameter.Type == ParameterType.QueryString)
                .ToDictionary(parameter => parameter.Name ?? string.Empty, parameter => parameter.Value?.ToString() ?? string.Empty);
            return Task.FromResult(responses.Length == 0
                ? new RestResponse { StatusCode = HttpStatusCode.OK, Content = "{}" }
                : responses[Math.Min(CallCount - 1, responses.Length - 1)]);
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
