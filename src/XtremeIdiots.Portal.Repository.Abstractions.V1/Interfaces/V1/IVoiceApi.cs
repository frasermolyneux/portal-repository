using MX.Api.Abstractions;
using XtremeIdiots.Portal.Repository.Abstractions.Models.V1.Voice;

namespace XtremeIdiots.Portal.Repository.Abstractions.Interfaces.V1;

public interface IVoiceApi
{
    Task<ApiResult<VoiceSnapshotDto>> Observe(Guid serverId, VoiceObservationDto observation, CancellationToken cancellationToken = default);
    Task<ApiResult<VoiceSnapshotDto>> GetSnapshot(Guid serverId, CancellationToken cancellationToken = default);
    Task<ApiResult<VoicePublicSnapshotDto>> GetPublicSnapshot(Guid serverId, CancellationToken cancellationToken = default);
    /// <summary>Searches voice identities. <paramref name="filterString"/> matches part of a nickname or a whole unique identifier.</summary>
    Task<ApiResult<CollectionModel<VoiceProfileSummaryDto>>> GetProfiles(string? filterString = null, int skipEntries = 0,
        int takeEntries = 20, VoiceProfilesOrder order = VoiceProfilesOrder.LastSeenDesc, CancellationToken cancellationToken = default);
    Task<ApiResult> PutIcon(Guid serverId, long iconId, VoiceIconDto icon, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Upgrade the Repository API client to store channel icons.");
    Task<ApiResult<VoiceIconDto>> GetIcon(Guid serverId, long iconId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Upgrade the Repository API client to read channel icons.");
    Task<ApiResult<VoiceProfileDto>> GetProfile(Guid voiceIdentityId, CancellationToken cancellationToken = default);
    Task<ApiResult<VoiceSessionPageDto>> GetSessions(Guid voiceIdentityId, DateTime? fromUtc = null, DateTime? toUtc = null,
        int skipEntries = 0, int takeEntries = 20, CancellationToken cancellationToken = default);
    Task<ApiResult> DeleteProfile(Guid voiceIdentityId, CancellationToken cancellationToken = default);
}
