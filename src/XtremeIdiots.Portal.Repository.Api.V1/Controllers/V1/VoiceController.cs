using System.Net;
using System.Text.Json;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MX.Api.Abstractions;
using MX.Api.Web.Extensions;
using XtremeIdiots.Portal.Repository.Abstractions.Constants.V1;
using XtremeIdiots.Portal.Repository.Abstractions.Interfaces.V1;
using XtremeIdiots.Portal.Repository.Abstractions.Models.V1.Voice;
using XtremeIdiots.Portal.Repository.Api.V1.Services;
using XtremeIdiots.Portal.Repository.DataLib;

namespace XtremeIdiots.Portal.RepositoryWebApi.Controllers.V1;

[ApiController]
[Authorize(Roles = "ServiceAccount")]
[ApiVersion(ApiVersions.V1)]
[Route("v{version:apiVersion}")]
public sealed class VoiceController(PortalDbContext context, TimeProvider? timeProvider = null) : ControllerBase, IVoiceApi
{
    private const int MaxIconsPerServer = 256;
    private static readonly TimeSpan Freshness = TimeSpan.FromSeconds(120);
    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;

    [HttpPut("voice-servers/{serverId:guid}/observations")]
    [ProducesResponseType<ApiResponse<VoiceSnapshotDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [RequestSizeLimit(2_097_152)]
    public async Task<IActionResult> Observe(Guid serverId, [FromBody] VoiceObservationDto observation, CancellationToken cancellationToken) =>
        (await ((IVoiceApi)this).Observe(serverId, observation, cancellationToken).ConfigureAwait(false)).ToHttpResult();

    [HttpGet("voice-servers/{serverId:guid}/snapshot")]
    [ProducesResponseType<ApiResponse<VoiceSnapshotDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> GetSnapshot(Guid serverId, CancellationToken cancellationToken) =>
        (await ((IVoiceApi)this).GetSnapshot(serverId, cancellationToken).ConfigureAwait(false)).ToHttpResult();

    [HttpGet("voice-servers/{serverId:guid}/public-snapshot")]
    [ProducesResponseType<ApiResponse<VoicePublicSnapshotDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> GetPublicSnapshot(Guid serverId, CancellationToken cancellationToken) =>
        (await ((IVoiceApi)this).GetPublicSnapshot(serverId, cancellationToken).ConfigureAwait(false)).ToHttpResult();

    [HttpGet("voice-profiles")]
    [ProducesResponseType<ApiResponse<CollectionModel<VoiceProfileSummaryDto>>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> GetProfiles([FromQuery] string? filterString = null, [FromQuery] int skipEntries = 0,
        [FromQuery] int takeEntries = 20, [FromQuery] VoiceProfilesOrder order = VoiceProfilesOrder.LastSeenDesc,
        CancellationToken cancellationToken = default) =>
        (await ((IVoiceApi)this).GetProfiles(filterString, skipEntries, takeEntries, order, cancellationToken)
            .ConfigureAwait(false)).ToHttpResult();

    [HttpPut("voice-servers/{serverId:guid}/icons/{iconId:long}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [RequestSizeLimit(131_072)]
    public async Task<IActionResult> PutIcon(Guid serverId, long iconId, [FromBody] VoiceIconDto icon, CancellationToken cancellationToken) =>
        (await ((IVoiceApi)this).PutIcon(serverId, iconId, icon, cancellationToken).ConfigureAwait(false)).ToHttpResult();

    [HttpGet("voice-servers/{serverId:guid}/icons/{iconId:long}")]
    [ProducesResponseType<ApiResponse<VoiceIconDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetIcon(Guid serverId, long iconId, CancellationToken cancellationToken) =>
        (await ((IVoiceApi)this).GetIcon(serverId, iconId, cancellationToken).ConfigureAwait(false)).ToHttpResult();

    [HttpGet("voice-profiles/{voiceIdentityId:guid}")]
    [ProducesResponseType<ApiResponse<VoiceProfileDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> GetProfile(Guid voiceIdentityId, CancellationToken cancellationToken) =>
        (await ((IVoiceApi)this).GetProfile(voiceIdentityId, cancellationToken).ConfigureAwait(false)).ToHttpResult();

    [HttpGet("voice-profiles/{voiceIdentityId:guid}/sessions")]
    [ProducesResponseType<ApiResponse<VoiceSessionPageDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> GetSessions(Guid voiceIdentityId, [FromQuery] DateTime? fromUtc = null,
        [FromQuery] DateTime? toUtc = null, [FromQuery] int skipEntries = 0, [FromQuery] int takeEntries = 20,
        CancellationToken cancellationToken = default) =>
        (await ((IVoiceApi)this).GetSessions(voiceIdentityId, fromUtc, toUtc, skipEntries, takeEntries, cancellationToken)
            .ConfigureAwait(false)).ToHttpResult();

    [HttpDelete("voice-profiles/{voiceIdentityId:guid}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteProfile(Guid voiceIdentityId, CancellationToken cancellationToken) =>
        (await ((IVoiceApi)this).DeleteProfile(voiceIdentityId, cancellationToken).ConfigureAwait(false)).ToHttpResult();

    async Task<ApiResult<VoiceSnapshotDto>> IVoiceApi.Observe(Guid serverId, VoiceObservationDto observation, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        if (!ValidObservation(observation, now))
        {
            return new ApiResult<VoiceSnapshotDto>(HttpStatusCode.BadRequest,
                new ApiResponse<VoiceSnapshotDto>(new ApiError("VOICE_INVALID_OBSERVATION", "A fresh UTC observation with valid, bounded channel and member data is required.")));
        }

        var strategy = context.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            context.ChangeTracker.Clear();
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            await VoiceDataLock.AcquireAsync(context, cancellationToken).ConfigureAwait(false);
            if (!ValidObservation(observation, clock.GetUtcNow().UtcDateTime))
            {
                return new ApiResult<VoiceSnapshotDto>(HttpStatusCode.BadRequest,
                    new ApiResponse<VoiceSnapshotDto>(new ApiError("VOICE_EXPIRED_OBSERVATION", "Observation expired while awaiting reconciliation.")));
            }
            if (!await IsVoiceServer(serverId, cancellationToken).ConfigureAwait(false))
            {
                return new ApiResult<VoiceSnapshotDto>(HttpStatusCode.NotFound);
            }

            var snapshot = await context.VoiceServerSnapshots.SingleOrDefaultAsync(s => s.GameServerId == serverId, cancellationToken)
                .ConfigureAwait(false);
            if (snapshot is not null && observation.ObservedUtc <= snapshot.LastAttemptUtc)
            {
                return new ApiResult<VoiceSnapshotDto>(HttpStatusCode.Conflict,
                    new ApiResponse<VoiceSnapshotDto>(new ApiError("VOICE_STALE_OBSERVATION", "Observation must be newer than the latest accepted attempt.")));
            }
            if (snapshot is null)
            {
                snapshot = new VoiceServerSnapshot { GameServerId = serverId };
                context.VoiceServerSnapshots.Add(snapshot);
            }
            var gap = snapshot.GapSinceUtc is not null ||
                      snapshot.ObservedUtc is not null && observation.ObservedUtc - snapshot.ObservedUtc.Value > Freshness;
            snapshot.LastAttemptUtc = observation.ObservedUtc;
            snapshot.LastAttemptStatus = (byte)observation.Status;
            snapshot.Revision = checked(snapshot.Revision + 1);

            if (observation.Status != VoiceObservationStatus.Complete)
            {
                snapshot.GapSinceUtc ??= snapshot.ObservedUtc ?? observation.ObservedUtc;
            }
            else
            {
                var sessions = await context.VoiceSessions.Where(s => s.GameServerId == serverId && s.EndUtc == null)
                    .ToListAsync(cancellationToken).ConfigureAwait(false);
                var people = observation.Members.Where(m => !m.IsQueryClient).ToList();
                var uniqueIdentifiers = people.Select(m => m.UniqueIdentifier).ToList();
                var identities = await context.VoiceIdentities.Where(i => uniqueIdentifiers.Contains(i.UniqueIdentifier))
                    .ToDictionaryAsync(i => i.UniqueIdentifier, StringComparer.Ordinal, cancellationToken).ConfigureAwait(false);
                var addedSessions = new List<VoiceSession>();
                var members = new List<VoiceMemberDto>();
                var present = new HashSet<Guid>();
                foreach (var member in people)
                {
                    if (!identities.TryGetValue(member.UniqueIdentifier, out var identity))
                    {
                        identity = new VoiceIdentity
                        {
                            VoiceIdentityId = Guid.NewGuid(),
                            UniqueIdentifier = member.UniqueIdentifier,
                            Nickname = member.Nickname,
                            FirstSeenUtc = observation.ObservedUtc,
                            LastSeenUtc = observation.ObservedUtc
                        };
                        context.VoiceIdentities.Add(identity);
                        identities.Add(member.UniqueIdentifier, identity);
                    }
                    // Other servers can deliver an older (but locally current) observation of this identity.
                    if (observation.ObservedUtc >= identity.LastSeenUtc)
                    {
                        identity.Nickname = member.Nickname;
                        identity.LastSeenUtc = observation.ObservedUtc;
                    }
                    if (observation.ObservedUtc < identity.FirstSeenUtc)
                    {
                        identity.FirstSeenUtc = observation.ObservedUtc;
                    }
                    present.Add(identity.VoiceIdentityId);
                    var session = sessions.SingleOrDefault(s => s.VoiceIdentityId == identity.VoiceIdentityId);
                    if (session is not null && (gap || session.ConnectionKey != member.ConnectionKey))
                    {
                        Close(session, gap ? VoiceSessionEndReason.ObservationGap : VoiceSessionEndReason.ConnectionChanged);
                        session = null;
                    }
                    if (session is null)
                    {
                        session = new VoiceSession
                        {
                            VoiceSessionId = Guid.NewGuid(),
                            VoiceIdentityId = identity.VoiceIdentityId,
                            GameServerId = serverId,
                            ConnectionKey = member.ConnectionKey,
                            StartUtc = observation.ObservedUtc,
                            LastConfirmedUtc = observation.ObservedUtc,
                            StartedAfterGap = gap
                        };
                        addedSessions.Add(session);
                    }
                    session.LastConfirmedUtc = observation.ObservedUtc;
                    session.CountryCode = member.CountryCode;
                    session.CountryName = member.CountryName;
                    members.Add(new VoiceMemberDto
                    {
                        VoiceIdentityId = identity.VoiceIdentityId,
                        ChannelId = member.ChannelId,
                        Order = member.Order,
                        Nickname = member.Nickname,
                        CountryCode = member.CountryCode,
                        CountryName = member.CountryName,
                        ServerGroupIds = member.ServerGroupIds,
                        ChannelGroupId = member.ChannelGroupId
                    });
                }
                foreach (var session in sessions.Where(s => s.EndUtc == null && !present.Contains(s.VoiceIdentityId)))
                {
                    Close(session, gap ? VoiceSessionEndReason.ObservationGap : VoiceSessionEndReason.MissingFromCompleteObservation);
                }
                // Close old rows before inserting replacements to honour the filtered one-open-session index.
                await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                context.VoiceSessions.AddRange(addedSessions);
                snapshot.ObservedUtc = observation.ObservedUtc;
                snapshot.GapSinceUtc = null;
                snapshot.SnapshotJson = JsonSerializer.Serialize(new VoiceSnapshotDto
                {
                    ServerId = serverId,
                    Channels = observation.Channels.OrderBy(c => c.ParentChannelId).ThenBy(c => c.Order).ThenBy(c => c.ChannelId).ToList(),
                    Members = members.OrderBy(m => m.ChannelId).ThenBy(m => m.Order).ThenBy(m => m.VoiceIdentityId).ToList()
                });
            }
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            // Read before committing: a retry after commit would reject the observation as stale.
            var projected = await WithStoredIcons(Project(snapshot, clock.GetUtcNow().UtcDateTime), cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return new ApiResponse<VoiceSnapshotDto>(projected).ToApiResult();
        }).ConfigureAwait(false);
    }

    async Task<ApiResult> IVoiceApi.PutIcon(Guid serverId, long iconId, VoiceIconDto icon, CancellationToken cancellationToken)
    {
        if (!VoiceIconImage.TryValidate(iconId, icon?.Content, out var contentType))
        {
            return new ApiResult(HttpStatusCode.BadRequest, new ApiResponse(new ApiError("VOICE_INVALID_ICON",
                "A PNG, JPEG or GIF of at most 64 KiB and 128x128 pixels, whose CRC32 is the icon ID, is required.")));
        }

        return await context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            context.ChangeTracker.Clear();
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            await VoiceDataLock.AcquireAsync(context, cancellationToken).ConfigureAwait(false);
            if (!await IsVoiceServer(serverId, cancellationToken).ConfigureAwait(false))
            {
                return new ApiResult(HttpStatusCode.NotFound);
            }
            var stored = await context.VoiceIcons.Where(i => i.GameServerId == serverId).Select(i => i.IconId)
                .ToListAsync(cancellationToken).ConfigureAwait(false);
            if (stored.Contains(iconId))
            {
                return new ApiResponse().ToApiResult();
            }
            if (stored.Count >= MaxIconsPerServer)
            {
                var snapshot = await context.VoiceServerSnapshots.AsNoTracking().SingleOrDefaultAsync(
                    s => s.GameServerId == serverId, cancellationToken).ConfigureAwait(false);
                var used = snapshot is null ? [] : ReadData(snapshot).Channels.Select(c => c.IconId).OfType<long>().ToHashSet();
                var unused = stored.Where(id => !used.Contains(id)).ToList();
                if (stored.Count - unused.Count >= MaxIconsPerServer)
                {
                    return new ApiResult(HttpStatusCode.Conflict, new ApiResponse(new ApiError("VOICE_ICON_LIMIT",
                        "The voice server already has the maximum number of icons in use.")));
                }
                // Key-only stubs avoid reading the image bytes of the rows being deleted.
                context.VoiceIcons.RemoveRange(unused.Select(id => new VoiceIcon { GameServerId = serverId, IconId = id }));
            }
            context.VoiceIcons.Add(new VoiceIcon
            {
                GameServerId = serverId,
                IconId = iconId,
                ContentType = contentType,
                Content = icon!.Content,
                CreatedUtc = clock.GetUtcNow().UtcDateTime
            });
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return new ApiResponse().ToApiResult();
        }).ConfigureAwait(false);
    }

    async Task<ApiResult<VoiceIconDto>> IVoiceApi.GetIcon(Guid serverId, long iconId, CancellationToken cancellationToken)
    {
        if (!await IsVoiceServer(serverId, cancellationToken).ConfigureAwait(false))
        {
            return new ApiResult<VoiceIconDto>(HttpStatusCode.NotFound);
        }
        var icon = await context.VoiceIcons.AsNoTracking().SingleOrDefaultAsync(
            i => i.GameServerId == serverId && i.IconId == iconId, cancellationToken).ConfigureAwait(false);
        return icon is null ? new ApiResult<VoiceIconDto>(HttpStatusCode.NotFound) :
            new ApiResponse<VoiceIconDto>(new VoiceIconDto { ContentType = icon.ContentType, Content = icon.Content }).ToApiResult();
    }

    private async Task<VoiceSnapshotDto> WithStoredIcons(VoiceSnapshotDto data, CancellationToken cancellationToken, bool reportMissing = true)
    {
        var observed = data.Channels.Select(c => c.IconId).OfType<long>().Distinct().ToList();
        if (observed.Count == 0)
        {
            return data;
        }
        var stored = (await context.VoiceIcons.AsNoTracking()
            .Where(i => i.GameServerId == data.ServerId && observed.Contains(i.IconId))
            .Select(i => i.IconId).ToListAsync(cancellationToken).ConfigureAwait(false)).ToHashSet();
        return data with
        {
            Channels = data.Channels.Select(c => c.IconId is { } id && !stored.Contains(id) ? c with { IconId = null } : c).ToList(),
            MissingIconIds = reportMissing ? observed.Where(id => !stored.Contains(id)).Take(MaxIconsPerServer).ToList() : []
        };
    }

    async Task<ApiResult<VoiceSnapshotDto>> IVoiceApi.GetSnapshot(Guid serverId, CancellationToken cancellationToken)
    {
        if (!await IsVoiceServer(serverId, cancellationToken).ConfigureAwait(false))
        {
            return new ApiResult<VoiceSnapshotDto>(HttpStatusCode.NotFound);
        }
        var snapshot = await context.VoiceServerSnapshots.AsNoTracking().SingleOrDefaultAsync(
            s => s.GameServerId == serverId, cancellationToken).ConfigureAwait(false);
        return new ApiResponse<VoiceSnapshotDto>(snapshot is null
            ? new VoiceSnapshotDto { ServerId = serverId }
            : await WithStoredIcons(Project(snapshot, clock.GetUtcNow().UtcDateTime), cancellationToken, reportMissing: false)
                .ConfigureAwait(false)).ToApiResult();
    }

    async Task<ApiResult<VoicePublicSnapshotDto>> IVoiceApi.GetPublicSnapshot(Guid serverId, CancellationToken cancellationToken)
    {
        var result = await ((IVoiceApi)this).GetSnapshot(serverId, cancellationToken).ConfigureAwait(false);
        if (result.StatusCode != HttpStatusCode.OK)
        {
            return new ApiResult<VoicePublicSnapshotDto>(result.StatusCode);
        }
        var snapshot = result.Result?.Data ?? throw new InvalidOperationException("Voice snapshot response is missing its data.");
        var online = snapshot.State == VoiceSnapshotState.Online;
        return new ApiResponse<VoicePublicSnapshotDto>(new VoicePublicSnapshotDto
        {
            ServerId = serverId,
            Revision = snapshot.Revision,
            ObservedUtc = snapshot.ObservedUtc,
            State = snapshot.State,
            Channels = online ? snapshot.Channels.Select(c => new VoicePublicChannelDto
            {
                ChannelId = c.ChannelId,
                ParentChannelId = c.ParentChannelId,
                Order = c.Order,
                Name = c.Name,
                IsSpacer = c.IsSpacer,
                PasswordProtected = c.PasswordProtected,
                IconId = c.IconId
            }).ToList() : [],
            Members = online ? snapshot.Members.Select(m => new VoicePublicMemberDto
            {
                ChannelId = m.ChannelId,
                Order = m.Order,
                Nickname = m.Nickname,
                CountryCode = m.CountryCode,
                CountryName = m.CountryName
            }).ToList() : []
        }).ToApiResult();
    }

    async Task<ApiResult<CollectionModel<VoiceProfileSummaryDto>>> IVoiceApi.GetProfiles(string? filterString, int skipEntries,
        int takeEntries, VoiceProfilesOrder order, CancellationToken cancellationToken)
    {
        if (skipEntries < 0 || takeEntries is < 1 or > 100 || filterString?.Length > 128 || !Enum.IsDefined(order))
        {
            return new ApiResult<CollectionModel<VoiceProfileSummaryDto>>(HttpStatusCode.BadRequest);
        }
        var identities = context.VoiceIdentities.AsNoTracking();
        var totalCount = await identities.CountAsync(cancellationToken).ConfigureAwait(false);
        var filter = filterString?.Trim();
        var filteredCount = totalCount;
        if (!string.IsNullOrEmpty(filter))
        {
            identities = identities.Where(i => i.Nickname.Contains(filter) || i.UniqueIdentifier == filter);
            filteredCount = await identities.CountAsync(cancellationToken).ConfigureAwait(false);
        }
        var ordered = order switch
        {
            VoiceProfilesOrder.LastSeenAsc => identities.OrderBy(i => i.LastSeenUtc),
            VoiceProfilesOrder.FirstSeenDesc => identities.OrderByDescending(i => i.FirstSeenUtc),
            VoiceProfilesOrder.FirstSeenAsc => identities.OrderBy(i => i.FirstSeenUtc),
            VoiceProfilesOrder.NicknameAsc => identities.OrderBy(i => i.Nickname),
            VoiceProfilesOrder.NicknameDesc => identities.OrderByDescending(i => i.Nickname),
            _ => identities.OrderByDescending(i => i.LastSeenUtc)
        };
        var rows = await ordered.ThenBy(i => i.VoiceIdentityId).Skip(skipEntries).Take(takeEntries)
            .Select(i => new VoiceProfileSummaryDto
            {
                VoiceIdentityId = i.VoiceIdentityId,
                Nickname = i.Nickname,
                FirstSeenUtc = i.FirstSeenUtc,
                LastSeenUtc = i.LastSeenUtc,
                CountryCode = i.VoiceSessions.OrderByDescending(s => s.StartUtc).ThenBy(s => s.VoiceSessionId).Select(s => s.CountryCode).FirstOrDefault(),
                CountryName = i.VoiceSessions.OrderByDescending(s => s.StartUtc).ThenBy(s => s.VoiceSessionId).Select(s => s.CountryName).FirstOrDefault(),
                SessionCount = i.VoiceSessions.Count
            }).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new ApiResponse<CollectionModel<VoiceProfileSummaryDto>>(new CollectionModel<VoiceProfileSummaryDto>(rows))
        {
            Pagination = new ApiPagination(totalCount, filteredCount, skipEntries, takeEntries)
        }.ToApiResult();
    }

    async Task<ApiResult<VoiceProfileDto>> IVoiceApi.GetProfile(Guid voiceIdentityId, CancellationToken cancellationToken)
    {
        var identity = await context.VoiceIdentities.AsNoTracking().SingleOrDefaultAsync(
            i => i.VoiceIdentityId == voiceIdentityId, cancellationToken).ConfigureAwait(false);
        return identity is null ? new ApiResult<VoiceProfileDto>(HttpStatusCode.NotFound) :
            new ApiResponse<VoiceProfileDto>(new VoiceProfileDto
            {
                VoiceIdentityId = identity.VoiceIdentityId,
                Nickname = identity.Nickname,
                FirstSeenUtc = identity.FirstSeenUtc,
                LastSeenUtc = identity.LastSeenUtc,
                UniqueIdentifier = identity.UniqueIdentifier
            }).ToApiResult();
    }

    async Task<ApiResult<VoiceSessionPageDto>> IVoiceApi.GetSessions(Guid voiceIdentityId, DateTime? fromUtc, DateTime? toUtc,
        int skipEntries, int takeEntries, CancellationToken cancellationToken)
    {
        if (skipEntries < 0 || takeEntries is < 1 or > 100 || fromUtc >= toUtc ||
            fromUtc is { Kind: not DateTimeKind.Utc } || toUtc is { Kind: not DateTimeKind.Utc })
        {
            return new ApiResult<VoiceSessionPageDto>(HttpStatusCode.BadRequest);
        }
        if (!await context.VoiceIdentities.AnyAsync(i => i.VoiceIdentityId == voiceIdentityId, cancellationToken).ConfigureAwait(false))
        {
            return new ApiResult<VoiceSessionPageDto>(HttpStatusCode.NotFound);
        }
        var sessions = context.VoiceSessions.AsNoTracking().Where(s => s.VoiceIdentityId == voiceIdentityId);
        if (fromUtc is not null)
        {
            sessions = sessions.Where(s => (s.EndUtc ?? s.LastConfirmedUtc) >= fromUtc);
        }
        if (toUtc is not null)
        {
            sessions = sessions.Where(s => s.StartUtc < toUtc);
        }
        var rows = await sessions.OrderByDescending(s => s.StartUtc).ThenBy(s => s.VoiceSessionId)
            .Skip(skipEntries).Take(takeEntries + 1).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new ApiResponse<VoiceSessionPageDto>(new VoiceSessionPageDto
        {
            HasMore = rows.Count > takeEntries,
            Items = rows.Take(takeEntries).Select(s => new VoiceSessionDto
            {
                VoiceSessionId = s.VoiceSessionId,
                ServerId = s.GameServerId,
                StartUtc = s.StartUtc,
                LastConfirmedUtc = s.LastConfirmedUtc,
                EndUtc = s.EndUtc,
                EndReason = s.EndReason is null ? null : (VoiceSessionEndReason)s.EndReason,
                StartedAfterGap = s.StartedAfterGap,
                CountryCode = s.CountryCode,
                CountryName = s.CountryName
            }).ToList()
        }).ToApiResult();
    }

    async Task<ApiResult> IVoiceApi.DeleteProfile(Guid voiceIdentityId, CancellationToken cancellationToken)
    {
        return await context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            context.ChangeTracker.Clear();
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            await VoiceDataLock.AcquireAsync(context, cancellationToken).ConfigureAwait(false);
            var identity = await context.VoiceIdentities.SingleOrDefaultAsync(i => i.VoiceIdentityId == voiceIdentityId, cancellationToken)
                .ConfigureAwait(false);
            if (identity is null)
            {
                return new ApiResult(HttpStatusCode.NotFound);
            }
            var sessions = await context.VoiceSessions.Where(s => s.VoiceIdentityId == voiceIdentityId)
                .ToListAsync(cancellationToken).ConfigureAwait(false);
            var serverIds = sessions.Select(s => s.GameServerId).Distinct().ToList();
            var snapshots = await context.VoiceServerSnapshots.Where(s => serverIds.Contains(s.GameServerId) && s.SnapshotJson != null)
                .ToListAsync(cancellationToken).ConfigureAwait(false);
            foreach (var snapshot in snapshots)
            {
                var data = ReadData(snapshot);
                snapshot.SnapshotJson = JsonSerializer.Serialize(data with
                {
                    Members = data.Members.Where(m => m.VoiceIdentityId != voiceIdentityId).ToList()
                });
                snapshot.Revision = checked(snapshot.Revision + 1);
            }
            context.VoiceSessions.RemoveRange(sessions);
            context.VoiceIdentities.Remove(identity);
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return new ApiResponse().ToApiResult();
        }).ConfigureAwait(false);
    }

    private Task<bool> IsVoiceServer(Guid serverId, CancellationToken cancellationToken) =>
        context.GameServers.AnyAsync(s => s.GameServerId == serverId && !s.Deleted && s.GameType == (int)GameType.TeamSpeak3, cancellationToken);

    private static void Close(VoiceSession session, VoiceSessionEndReason reason)
    {
        session.EndUtc = session.LastConfirmedUtc;
        session.EndReason = (byte)reason;
    }

    private static VoiceSnapshotDto ReadData(VoiceServerSnapshot snapshot) =>
        snapshot.SnapshotJson is null ? new VoiceSnapshotDto() :
        JsonSerializer.Deserialize<VoiceSnapshotDto>(snapshot.SnapshotJson)
            ?? throw new InvalidOperationException("Persisted voice snapshot is invalid.");

    private static VoiceSnapshotDto Project(VoiceServerSnapshot snapshot, DateTime now)
    {
        var status = (VoiceObservationStatus)snapshot.LastAttemptStatus;
        var state = now - snapshot.LastAttemptUtc > Freshness
            ? snapshot.ObservedUtc is null ? VoiceSnapshotState.Unknown : VoiceSnapshotState.Stale
            : status == VoiceObservationStatus.Unreachable ? VoiceSnapshotState.Offline
            : status != VoiceObservationStatus.Complete ? VoiceSnapshotState.Unknown
            : snapshot.ObservedUtc is null ? VoiceSnapshotState.Unknown
            : now - snapshot.ObservedUtc > Freshness ? VoiceSnapshotState.Stale : VoiceSnapshotState.Online;
        return ReadData(snapshot) with
        {
            ServerId = snapshot.GameServerId,
            Revision = snapshot.Revision,
            ObservedUtc = snapshot.ObservedUtc,
            LastAttemptUtc = snapshot.LastAttemptUtc,
            GapSinceUtc = snapshot.GapSinceUtc,
            State = state
        };
    }

    private static bool ValidObservation(VoiceObservationDto? observation, DateTime now)
    {
        if (observation is null || observation.SchemaVersion != 1 || !Enum.IsDefined(observation.Status) ||
            observation.ObservedUtc.Kind != DateTimeKind.Utc || now - observation.ObservedUtc > Freshness ||
            observation.ObservedUtc > now.AddSeconds(5) || observation.Channels is null || observation.Members is null ||
            observation.Channels.Count > 1024 || observation.Members.Count > 2048)
        {
            return false;
        }
        if (observation.Status != VoiceObservationStatus.Complete)
        {
            return true;
        }
        if (observation.Channels.Any(c => c is null || c.ChannelId <= 0 || c.Order < 0 ||
            string.IsNullOrWhiteSpace(c.Name) || c.Name.Length > 128 || c.Topic?.Length > 1024 ||
            c.Description?.Length > 8192 || c.Kind?.Length > 32 || c.IconId is <= 0 or > uint.MaxValue) ||
            observation.Channels.Select(c => c.ChannelId).Distinct().Count() != observation.Channels.Count)
        {
            return false;
        }
        var channels = observation.Channels.ToDictionary(c => c.ChannelId);
        foreach (var channel in observation.Channels)
        {
            var visited = new HashSet<long> { channel.ChannelId };
            var parent = channel.ParentChannelId;
            while (parent is not null)
            {
                if (!channels.TryGetValue(parent.Value, out var ancestor) || !visited.Add(parent.Value) || visited.Count > 32)
                {
                    return false;
                }
                parent = ancestor.ParentChannelId;
            }
        }
        var people = observation.Members.Where(m => m is not null && !m.IsQueryClient).ToList();
        return !observation.Members.Any(m => m is null) &&
            people.All(m => ExactKey(m.UniqueIdentifier, 88) && ExactKey(m.ConnectionKey, 128) &&
                !string.IsNullOrWhiteSpace(m.Nickname) && m.Nickname.Length <= 128 &&
                channels.ContainsKey(m.ChannelId) && m.Order >= 0 && m.ServerGroupIds is not null &&
                m.ServerGroupIds.Count <= 128 && m.ServerGroupIds.All(id => id > 0) &&
                (m.CountryCode is null || m.CountryCode.Length == 2 && m.CountryCode.All(char.IsAsciiLetterUpper)) &&
                m.CountryName?.Length is not > 100) &&
            people.Select(m => m.UniqueIdentifier).Distinct(StringComparer.Ordinal).Count() == people.Count &&
            people.Select(m => m.ConnectionKey).Distinct(StringComparer.Ordinal).Count() == people.Count;
    }

    private static bool ExactKey(string? value, int length) =>
        !string.IsNullOrEmpty(value) && value.Length <= length && value.All(c => c is >= '!' and <= '~');
}
