using System.Collections.Concurrent;
using System.Net;
using MX.Api.Abstractions;
using XtremeIdiots.Portal.Repository.Abstractions.Interfaces.V1;
using XtremeIdiots.Portal.Repository.Abstractions.Models.V1.Voice;

namespace XtremeIdiots.Portal.Repository.Api.Client.Testing.Fakes;

/// <summary>Canned voice responses; deliberately does not simulate collector reconciliation.</summary>
public sealed class FakeVoiceApi : IVoiceApi
{
    private readonly ConcurrentDictionary<Guid, VoiceSnapshotDto> snapshots = new();
    private readonly ConcurrentDictionary<Guid, VoicePublicSnapshotDto> publicSnapshots = new();
    private readonly ConcurrentDictionary<Guid, VoiceProfileDto> profiles = new();
    private readonly ConcurrentDictionary<Guid, IReadOnlyList<VoiceSessionDto>> sessions = new();

    public FakeVoiceApi SetSnapshot(VoiceSnapshotDto snapshot) { snapshots[snapshot.ServerId] = snapshot; return this; }
    public FakeVoiceApi SetPublicSnapshot(VoicePublicSnapshotDto snapshot) { publicSnapshots[snapshot.ServerId] = snapshot; return this; }
    public FakeVoiceApi SetProfile(VoiceProfileDto profile, IReadOnlyList<VoiceSessionDto>? history = null)
    {
        profiles[profile.VoiceIdentityId] = profile;
        sessions[profile.VoiceIdentityId] = history ?? [];
        return this;
    }
    public FakeVoiceApi Reset()
    {
        snapshots.Clear(); publicSnapshots.Clear(); profiles.Clear(); sessions.Clear();
        return this;
    }
    public Task<ApiResult<VoiceSnapshotDto>> Observe(Guid serverId, VoiceObservationDto observation, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        throw new NotSupportedException("Configure snapshot responses; this fake does not perform observation reconciliation.");
    }
    public Task<ApiResult<VoiceSnapshotDto>> GetSnapshot(Guid serverId, CancellationToken cancellationToken = default) =>
        Get(snapshots, serverId, cancellationToken);
    public Task<ApiResult<VoicePublicSnapshotDto>> GetPublicSnapshot(Guid serverId, CancellationToken cancellationToken = default) =>
        Get(publicSnapshots, serverId, cancellationToken);
    public Task<ApiResult<VoiceProfileDto>> GetProfile(Guid voiceIdentityId, CancellationToken cancellationToken = default) =>
        Get(profiles, voiceIdentityId, cancellationToken);
    public Task<ApiResult<VoiceSessionPageDto>> GetSessions(Guid voiceIdentityId, DateTime? fromUtc = null, DateTime? toUtc = null,
        int skipEntries = 0, int takeEntries = 20, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (skipEntries < 0 || takeEntries is < 1 or > 100 || fromUtc >= toUtc ||
            fromUtc is { Kind: not DateTimeKind.Utc } || toUtc is { Kind: not DateTimeKind.Utc })
        {
            return Task.FromResult(new ApiResult<VoiceSessionPageDto>(HttpStatusCode.BadRequest));
        }
        if (!sessions.TryGetValue(voiceIdentityId, out var history))
        {
            return Task.FromResult(new ApiResult<VoiceSessionPageDto>(HttpStatusCode.NotFound));
        }
        var rows = history.Where(s => (fromUtc is null || (s.EndUtc ?? s.LastConfirmedUtc) >= fromUtc) &&
            (toUtc is null || s.StartUtc < toUtc)).OrderByDescending(s => s.StartUtc).ThenBy(s => s.VoiceSessionId)
            .Skip(skipEntries).Take(takeEntries + 1).ToList();
        return Task.FromResult(new ApiResult<VoiceSessionPageDto>(HttpStatusCode.OK, new ApiResponse<VoiceSessionPageDto>(
            new VoiceSessionPageDto { Items = rows.Take(takeEntries).ToList(), HasMore = rows.Count > takeEntries })));
    }
    public Task<ApiResult> DeleteProfile(Guid voiceIdentityId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!profiles.TryRemove(voiceIdentityId, out _))
        {
            return Task.FromResult(new ApiResult(HttpStatusCode.NotFound));
        }
        sessions.TryRemove(voiceIdentityId, out _);
        foreach (var (serverId, snapshot) in snapshots)
        {
            var erasedMembers = snapshot.Members.Where(m => m.VoiceIdentityId == voiceIdentityId).Select(m => new VoicePublicMemberDto
            {
                ChannelId = m.ChannelId,
                Order = m.Order,
                Nickname = m.Nickname,
                CountryCode = m.CountryCode,
                CountryName = m.CountryName
            }).ToList();
            if (erasedMembers.Count == 0)
            {
                continue;
            }
            snapshots[serverId] = snapshot with
            {
                Revision = checked(snapshot.Revision + 1),
                Members = snapshot.Members.Where(m => m.VoiceIdentityId != voiceIdentityId).ToList()
            };
            if (publicSnapshots.TryGetValue(serverId, out var publicSnapshot))
            {
                var remaining = publicSnapshot.Members.ToList();
                foreach (var member in erasedMembers)
                {
                    remaining.Remove(member);
                }
                publicSnapshots[serverId] = publicSnapshot with
                {
                    Revision = snapshots[serverId].Revision,
                    Members = remaining
                };
            }
        }
        return Task.FromResult(new ApiResult(HttpStatusCode.OK, new ApiResponse()));
    }
    private static Task<ApiResult<T>> Get<T>(ConcurrentDictionary<Guid, T> values, Guid id, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return Task.FromResult(values.TryGetValue(id, out var value)
            ? new ApiResult<T>(HttpStatusCode.OK, new ApiResponse<T>(value))
            : new ApiResult<T>(HttpStatusCode.NotFound));
    }
}
