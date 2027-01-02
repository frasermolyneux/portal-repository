using System.Globalization;
using Microsoft.Extensions.Logging;
using MX.Api.Abstractions;
using MX.Api.Client;
using MX.Api.Client.Auth;
using MX.Api.Client.Extensions;
using RestSharp;
using XtremeIdiots.Portal.Repository.Abstractions.Interfaces.V1;
using XtremeIdiots.Portal.Repository.Abstractions.Models.V1.Voice;

namespace XtremeIdiots.Portal.Repository.Api.Client.V1;

public sealed class VoiceApi(ILogger<BaseApi<RepositoryApiClientOptions>> logger, IApiTokenProvider apiTokenProvider,
    IRestClientService restClientService, RepositoryApiClientOptions options)
    : BaseApi<RepositoryApiClientOptions>(logger, apiTokenProvider, restClientService, options), IVoiceApi
{
    public async Task<ApiResult<VoiceSnapshotDto>> Observe(Guid serverId, VoiceObservationDto observation, CancellationToken cancellationToken = default)
    {
        var request = await CreateRequestAsync($"v1/voice-servers/{serverId}/observations", Method.Put, cancellationToken).ConfigureAwait(false);
        request.AddJsonBody(observation);
        return (await ExecuteAsync(request, cancellationToken).ConfigureAwait(false)).ToApiResult<VoiceSnapshotDto>();
    }

    public async Task<ApiResult<VoiceSnapshotDto>> GetSnapshot(Guid serverId, CancellationToken cancellationToken = default)
    {
        var request = await CreateRequestAsync($"v1/voice-servers/{serverId}/snapshot", Method.Get, cancellationToken).ConfigureAwait(false);
        return (await ExecuteAsync(request, cancellationToken).ConfigureAwait(false)).ToApiResult<VoiceSnapshotDto>();
    }

    public async Task<ApiResult<VoicePublicSnapshotDto>> GetPublicSnapshot(Guid serverId, CancellationToken cancellationToken = default)
    {
        var request = await CreateRequestAsync($"v1/voice-servers/{serverId}/public-snapshot", Method.Get, cancellationToken).ConfigureAwait(false);
        return (await ExecuteAsync(request, cancellationToken).ConfigureAwait(false)).ToApiResult<VoicePublicSnapshotDto>();
    }

    public async Task<ApiResult<CollectionModel<VoiceProfileSummaryDto>>> GetProfiles(string? filterString = null, int skipEntries = 0,
        int takeEntries = 20, VoiceProfilesOrder order = VoiceProfilesOrder.LastSeenDesc, CancellationToken cancellationToken = default)
    {
        var request = await CreateRequestAsync("v1/voice-profiles", Method.Get, cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(filterString))
        {
            request.AddQueryParameter("filterString", filterString);
        }
        request.AddQueryParameter("skipEntries", skipEntries.ToString(CultureInfo.InvariantCulture));
        request.AddQueryParameter("takeEntries", takeEntries.ToString(CultureInfo.InvariantCulture));
        request.AddQueryParameter("order", order.ToString());
        return (await ExecuteAsync(request, cancellationToken).ConfigureAwait(false)).ToApiResult<CollectionModel<VoiceProfileSummaryDto>>();
    }

    public async Task<ApiResult> PutIcon(Guid serverId, long iconId, VoiceIconDto icon, CancellationToken cancellationToken = default)
    {
        var request = await CreateRequestAsync($"v1/voice-servers/{serverId}/icons/{iconId}", Method.Put, cancellationToken).ConfigureAwait(false);
        request.AddJsonBody(icon);
        return (await ExecuteAsync(request, cancellationToken).ConfigureAwait(false)).ToApiResult();
    }

    public async Task<ApiResult<VoiceIconDto>> GetIcon(Guid serverId, long iconId, CancellationToken cancellationToken = default)
    {
        var request = await CreateRequestAsync($"v1/voice-servers/{serverId}/icons/{iconId}", Method.Get, cancellationToken).ConfigureAwait(false);
        return (await ExecuteAsync(request, cancellationToken).ConfigureAwait(false)).ToApiResult<VoiceIconDto>();
    }

    public async Task<ApiResult<VoiceProfileDto>> GetProfile(Guid voiceIdentityId, CancellationToken cancellationToken = default)
    {
        var request = await CreateRequestAsync($"v1/voice-profiles/{voiceIdentityId}", Method.Get, cancellationToken).ConfigureAwait(false);
        return (await ExecuteAsync(request, cancellationToken).ConfigureAwait(false)).ToApiResult<VoiceProfileDto>();
    }

    public async Task<ApiResult<VoiceSessionPageDto>> GetSessions(Guid voiceIdentityId, DateTime? fromUtc = null, DateTime? toUtc = null,
        int skipEntries = 0, int takeEntries = 20, CancellationToken cancellationToken = default)
    {
        var request = await CreateRequestAsync($"v1/voice-profiles/{voiceIdentityId}/sessions", Method.Get, cancellationToken).ConfigureAwait(false);
        if (fromUtc is not null)
        {
            request.AddQueryParameter("fromUtc", fromUtc.Value.ToString("O", CultureInfo.InvariantCulture));
        }
        if (toUtc is not null)
        {
            request.AddQueryParameter("toUtc", toUtc.Value.ToString("O", CultureInfo.InvariantCulture));
        }
        request.AddQueryParameter("skipEntries", skipEntries.ToString(CultureInfo.InvariantCulture));
        request.AddQueryParameter("takeEntries", takeEntries.ToString(CultureInfo.InvariantCulture));
        return (await ExecuteAsync(request, cancellationToken).ConfigureAwait(false)).ToApiResult<VoiceSessionPageDto>();
    }

    public async Task<ApiResult> DeleteProfile(Guid voiceIdentityId, CancellationToken cancellationToken = default)
    {
        var request = await CreateRequestAsync($"v1/voice-profiles/{voiceIdentityId}", Method.Delete, cancellationToken).ConfigureAwait(false);
        return (await ExecuteAsync(request, cancellationToken).ConfigureAwait(false)).ToApiResult();
    }
}
