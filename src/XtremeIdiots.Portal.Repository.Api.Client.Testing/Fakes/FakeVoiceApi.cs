using System.Collections.Concurrent;
using System.Data.SqlTypes;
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

    private readonly ConcurrentDictionary<(Guid ServerId, long IconId), VoiceIconDto> icons = new();

    public FakeVoiceApi SetSnapshot(VoiceSnapshotDto snapshot) { snapshots[snapshot.ServerId] = snapshot; return this; }
    public FakeVoiceApi SetPublicSnapshot(VoicePublicSnapshotDto snapshot) { publicSnapshots[snapshot.ServerId] = snapshot; return this; }
    public FakeVoiceApi SetProfile(VoiceProfileDto profile, IReadOnlyList<VoiceSessionDto>? history = null)
    {
        profiles[profile.VoiceIdentityId] = profile;
        sessions[profile.VoiceIdentityId] = history ?? [];
        return this;
    }
    public FakeVoiceApi SetIcon(Guid serverId, long iconId, VoiceIconDto icon) { icons[(serverId, iconId)] = icon; return this; }
    public FakeVoiceApi Reset()
    {
        snapshots.Clear(); publicSnapshots.Clear(); profiles.Clear(); sessions.Clear(); icons.Clear();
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
    public Task<ApiResult<CollectionModel<VoiceProfileSummaryDto>>> GetProfiles(string? filterString = null, int skipEntries = 0,
        int takeEntries = 20, VoiceProfilesOrder order = VoiceProfilesOrder.LastSeenDesc, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (skipEntries < 0 || takeEntries is < 1 or > 100 || filterString?.Length > 128 || !Enum.IsDefined(order))
        {
            return Task.FromResult(new ApiResult<CollectionModel<VoiceProfileSummaryDto>>(HttpStatusCode.BadRequest));
        }
        var filter = filterString?.Trim();
        var matches = profiles.Values.Where(p => string.IsNullOrEmpty(filter) ||
            p.Nickname.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(p.UniqueIdentifier, filter, StringComparison.Ordinal)).ToList();
        var ordered = order switch
        {
            VoiceProfilesOrder.LastSeenAsc => matches.OrderBy(p => p.LastSeenUtc),
            VoiceProfilesOrder.FirstSeenDesc => matches.OrderByDescending(p => p.FirstSeenUtc),
            VoiceProfilesOrder.FirstSeenAsc => matches.OrderBy(p => p.FirstSeenUtc),
            VoiceProfilesOrder.NicknameAsc => matches.OrderBy(p => p.Nickname, StringComparer.OrdinalIgnoreCase),
            VoiceProfilesOrder.NicknameDesc => matches.OrderByDescending(p => p.Nickname, StringComparer.OrdinalIgnoreCase),
            _ => matches.OrderByDescending(p => p.LastSeenUtc)
        };
        // SQL Server orders uniqueidentifier differently from Guid, so tie-break the same way as the API.
        var rows = ordered.ThenBy(p => new SqlGuid(p.VoiceIdentityId)).Skip(skipEntries).Take(takeEntries).Select(p =>
        {
            var history = sessions.GetValueOrDefault(p.VoiceIdentityId) ?? [];
            var latest = history.OrderByDescending(s => s.StartUtc).ThenBy(s => new SqlGuid(s.VoiceSessionId)).FirstOrDefault();
            return new VoiceProfileSummaryDto
            {
                VoiceIdentityId = p.VoiceIdentityId,
                Nickname = p.Nickname,
                FirstSeenUtc = p.FirstSeenUtc,
                LastSeenUtc = p.LastSeenUtc,
                CountryCode = latest?.CountryCode,
                CountryName = latest?.CountryName,
                SessionCount = history.Count
            };
        }).ToList();
        return Task.FromResult(new ApiResult<CollectionModel<VoiceProfileSummaryDto>>(HttpStatusCode.OK,
            new ApiResponse<CollectionModel<VoiceProfileSummaryDto>>(new CollectionModel<VoiceProfileSummaryDto>(rows))
            {
                Pagination = new ApiPagination(profiles.Count, matches.Count, skipEntries, takeEntries)
            }));
    }

    public Task<ApiResult> PutIcon(Guid serverId, long iconId, VoiceIconDto icon, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Like the service, the stored type comes from the bytes rather than the request.
        var contentType = icon.Content switch
        {
            [0x89, 0x50, 0x4E, 0x47, ..] => "image/png",
            [0x47, 0x49, 0x46, 0x38, ..] => "image/gif",
            [0xFF, 0xD8, 0xFF, ..] => "image/jpeg",
            _ => null
        };
        if (contentType is null)
        {
            return Task.FromResult(new ApiResult(HttpStatusCode.BadRequest));
        }
        icons[(serverId, iconId)] = icon with { ContentType = contentType };
        return Task.FromResult(new ApiResult(HttpStatusCode.OK, new ApiResponse()));
    }
    public Task<ApiResult<VoiceIconDto>> GetIcon(Guid serverId, long iconId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(icons.TryGetValue((serverId, iconId), out var icon)
            ? new ApiResult<VoiceIconDto>(HttpStatusCode.OK, new ApiResponse<VoiceIconDto>(icon))
            : new ApiResult<VoiceIconDto>(HttpStatusCode.NotFound));
    }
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
