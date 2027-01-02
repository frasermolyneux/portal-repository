using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Xunit;
using XtremeIdiots.Portal.Repository.Abstractions.Constants.V1;
using XtremeIdiots.Portal.Repository.Abstractions.Interfaces.V1;
using XtremeIdiots.Portal.Repository.Abstractions.Models.V1.Voice;
using XtremeIdiots.Portal.Repository.Api.Tests.V1.TestHelpers;
using XtremeIdiots.Portal.Repository.DataLib;
using XtremeIdiots.Portal.RepositoryWebApi.Controllers.V1;

namespace XtremeIdiots.Portal.Repository.Api.Tests.V1.Controllers.V1;

public sealed class VoiceControllerTests
{
    [Fact]
    public async Task ObservationResponseUsesTheClockAfterReconciliation()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var server = await Seed(context);
        var observed = DateTimeOffset.UtcNow;
        var api = (IVoiceApi)new VoiceController(context, new ProjectionClock(observed));
        var result = await api.Observe(server, Observation(observed.UtcDateTime));
        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        Assert.Equal(VoiceSnapshotState.Stale, result.Result!.Data!.State);
        Assert.Equal(observed.UtcDateTime, result.Result.Data.ObservedUtc);
        Assert.Single(result.Result.Data.Members);
    }

    [Fact]
    public async Task FreshnessBoundaryIs120SecondsAndNonVoiceServersAreUnavailable()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var server = await Seed(context);
        var time = new Clock();
        var api = (IVoiceApi)new VoiceController(context, time);
        var start = time.GetUtcNow().UtcDateTime;
        await api.Observe(server, Observation(start));
        time.Advance(120);
        Assert.Equal(VoiceSnapshotState.Online, (await api.GetPublicSnapshot(server)).Result!.Data!.State);
        Assert.Equal(HttpStatusCode.BadRequest, (await api.Observe(server, Observation(time.GetUtcNow().UtcDateTime.AddSeconds(6)))).StatusCode);
        context.GameServers.Single().GameType = (int)GameType.CallOfDuty4;
        await context.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await api.GetSnapshot(server)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await api.Observe(server, Observation(time.GetUtcNow().UtcDateTime))).StatusCode);
    }

    [Fact]
    public async Task CompleteSnapshotsTrackIdentityAcrossRenameAndInferDisconnect()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var server = await Seed(context);
        var time = new Clock();
        var api = (IVoiceApi)new VoiceController(context, time);
        var start = time.GetUtcNow().UtcDateTime;
        var first = await api.Observe(server, Observation(start));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var identity = Assert.Single(await context.VoiceIdentities.ToListAsync());
        time.Advance(30);
        var renamed = Observation(time.GetUtcNow().UtcDateTime) with
        {
            Members = [Member() with { Nickname = "Renamed", CountryCode = "GB", CountryName = "United Kingdom" }]
        };
        await api.Observe(server, renamed);
        var session = Assert.Single(await context.VoiceSessions.ToListAsync());
        Assert.Equal(start, session.StartUtc);
        Assert.Equal(renamed.ObservedUtc, session.LastConfirmedUtc);
        Assert.Null(session.EndUtc);
        Assert.Equal("Renamed", (await api.GetProfile(identity.VoiceIdentityId)).Result!.Data!.Nickname);
        time.Advance(30);
        await api.Observe(server, Observation(time.GetUtcNow().UtcDateTime) with { Members = [] });
        session = Assert.Single(await context.VoiceSessions.ToListAsync());
        Assert.Equal(renamed.ObservedUtc, session.EndUtc);
        Assert.Equal((byte)VoiceSessionEndReason.MissingFromCompleteObservation, session.EndReason);
    }

    [Fact]
    public async Task ProfileListSearchesPagesAndReportsLatestCountryWithoutExposingUid()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var server = await Seed(context);
        var time = new Clock();
        var api = (IVoiceApi)new VoiceController(context, time);
        await api.Observe(server, Observation(time.GetUtcNow().UtcDateTime) with
        {
            Members = [Member() with { Nickname = "Alpha", CountryCode = "GB", CountryName = "United Kingdom" }]
        });
        time.Advance(30);
        await api.Observe(server, Observation(time.GetUtcNow().UtcDateTime) with { Members = [] });
        time.Advance(30);
        await api.Observe(server, Observation(time.GetUtcNow().UtcDateTime) with
        {
            Members = [Member() with { Nickname = "Alpha", CountryCode = "DE", CountryName = "Germany" }]
        });
        var uid = (await context.VoiceIdentities.SingleAsync()).UniqueIdentifier;

        var all = (await api.GetProfiles()).Result!;
        var row = Assert.Single(all.Data!.Items!);
        Assert.Equal("Alpha", row.Nickname);
        Assert.Equal("DE", row.CountryCode);
        Assert.Equal(2, row.SessionCount);
        Assert.Equal(1, all.Pagination!.TotalCount);
        Assert.Equal(uid, (await api.GetProfile(row.VoiceIdentityId)).Result!.Data!.UniqueIdentifier);
        Assert.Single((await api.GetProfiles("lph")).Result!.Data!.Items!);
        Assert.Single((await api.GetProfiles(uid)).Result!.Data!.Items!);
        var none = (await api.GetProfiles("nobody")).Result!;
        Assert.Empty(none.Data!.Items!);
        Assert.Equal(1, none.Pagination!.TotalCount);
        Assert.Equal(0, none.Pagination.FilteredCount);
        Assert.Equal(HttpStatusCode.BadRequest, (await api.GetProfiles(takeEntries: 101)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await api.GetProfiles(skipEntries: -1)).StatusCode);
        Assert.DoesNotContain(uid, JsonSerializer.Serialize((await api.GetPublicSnapshot(server)).Result!.Data));
    }

    [Theory]
    [InlineData(VoiceObservationStatus.Partial)]
    [InlineData(VoiceObservationStatus.QueryFailed)]
    [InlineData(VoiceObservationStatus.Unreachable)]
    public async Task FailedOrPartialObservationPreservesLastGoodAndDoesNotDisconnect(VoiceObservationStatus status)
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var server = await Seed(context);
        var time = new Clock();
        var api = (IVoiceApi)new VoiceController(context, time);
        await api.Observe(server, Observation(time.GetUtcNow().UtcDateTime));
        time.Advance(30);
        var failed = await api.Observe(server, new VoiceObservationDto
        {
            ObservedUtc = time.GetUtcNow().UtcDateTime,
            Status = status,
            Channels = [new VoiceChannelDto { ChannelId = 1, ParentChannelId = 99, Name = "Incomplete tree" }],
            Members = [Member() with { ChannelId = 99 }]
        });
        Assert.Equal(HttpStatusCode.OK, failed.StatusCode);
        Assert.Single(failed.Result!.Data!.Members);
        Assert.NotNull(failed.Result.Data.GapSinceUtc);
        Assert.Null((await context.VoiceSessions.SingleAsync()).EndUtc);
        var publicData = (await api.GetPublicSnapshot(server)).Result!.Data!;
        Assert.Empty(publicData.Members);
        Assert.Equal(status == VoiceObservationStatus.Unreachable ? VoiceSnapshotState.Offline : VoiceSnapshotState.Unknown, publicData.State);
        time.Advance(30);
        await api.Observe(server, Observation(time.GetUtcNow().UtcDateTime));
        var sessions = await context.VoiceSessions.OrderBy(s => s.StartUtc).ToListAsync();
        Assert.Equal(2, sessions.Count);
        Assert.Equal((byte)VoiceSessionEndReason.ObservationGap, sessions[0].EndReason);
        Assert.True(sessions[1].StartedAfterGap);
    }

    [Fact]
    public async Task TimeGapDoesNotInventContinuousPresenceAndStaleSnapshotHasNoPublicRoster()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var server = await Seed(context);
        var time = new Clock();
        var api = (IVoiceApi)new VoiceController(context, time);
        await api.Observe(server, Observation(time.GetUtcNow().UtcDateTime));
        time.Advance(121);
        var stale = (await api.GetPublicSnapshot(server)).Result!.Data!;
        Assert.Equal(VoiceSnapshotState.Stale, stale.State);
        Assert.Empty(stale.Members);
        Assert.Null((await context.VoiceSessions.SingleAsync()).EndUtc);
        await api.Observe(server, Observation(time.GetUtcNow().UtcDateTime));
        var sessions = await context.VoiceSessions.OrderBy(s => s.StartUtc).ToListAsync();
        Assert.Equal(2, sessions.Count);
        Assert.Equal(sessions[0].LastConfirmedUtc, sessions[0].EndUtc);
        Assert.Equal((byte)VoiceSessionEndReason.ObservationGap, sessions[0].EndReason);
    }

    [Fact]
    public async Task ReconnectionSplitsSessionAndUidIsCaseSensitive()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var server = await Seed(context);
        var time = new Clock();
        var api = (IVoiceApi)new VoiceController(context, time);
        await api.Observe(server, Observation(time.GetUtcNow().UtcDateTime));
        time.Advance(10);
        await api.Observe(server, Observation(time.GetUtcNow().UtcDateTime) with
        {
            Members = [Member() with { ConnectionKey = "connection-2" }, Member() with { UniqueIdentifier = "UID", ConnectionKey = "connection-3" }]
        });
        Assert.Equal(2, await context.VoiceIdentities.CountAsync());
        Assert.Equal(3, await context.VoiceSessions.CountAsync());
        Assert.Equal((byte)VoiceSessionEndReason.ConnectionChanged,
            (await context.VoiceSessions.SingleAsync(s => s.EndUtc != null)).EndReason);
    }

    [Fact]
    public async Task RejectsReplayOlderDataInvalidTreeAndDelayedCompleteWithoutChangingLastGood()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var server = await Seed(context);
        var time = new Clock();
        var api = (IVoiceApi)new VoiceController(context, time);
        var valid = Observation(time.GetUtcNow().UtcDateTime);
        await api.Observe(server, valid);
        Assert.Equal(HttpStatusCode.Conflict, (await api.Observe(server, valid)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await api.Observe(server, valid with { ObservedUtc = valid.ObservedUtc.AddSeconds(-1) })).StatusCode);
        time.Advance(10);
        var invalid = Observation(time.GetUtcNow().UtcDateTime) with
        {
            Channels = [new VoiceChannelDto { ChannelId = 1, ParentChannelId = 1, Name = "Cycle" }]
        };
        Assert.Equal(HttpStatusCode.BadRequest, (await api.Observe(server, invalid)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await api.Observe(server, valid with { ObservedUtc = valid.ObservedUtc.AddMinutes(-3) })).StatusCode);
        Assert.Equal(1, (await api.GetSnapshot(server)).Result!.Data!.Revision);
        Assert.Null((await context.VoiceSessions.SingleAsync()).EndUtc);
    }

    [Fact]
    public async Task PublicProjectionAllowsOnlyApprovedFieldsAndOmitsQueryClients()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var server = await Seed(context);
        var time = new Clock();
        var api = (IVoiceApi)new VoiceController(context, time);
        await api.Observe(server, Observation(time.GetUtcNow().UtcDateTime) with
        {
            Members = [Member() with { CountryCode = "GB", ServerGroupIds = [16] }, new VoiceObservedMemberDto { IsQueryClient = true }]
        });
        var data = (await api.GetPublicSnapshot(server)).Result!.Data!;
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(data));
        Assert.Equal(new[] { "ChannelId", "Order", "Nickname", "CountryCode", "CountryName" },
            json.RootElement.GetProperty("Members")[0].EnumerateObject().Select(p => p.Name));
        Assert.Equal(new[] { "ChannelId", "ParentChannelId", "Order", "Name", "IsSpacer", "PasswordProtected", "IconId" },
            json.RootElement.GetProperty("Channels")[0].EnumerateObject().Select(p => p.Name));
        Assert.Equal("GB", data.Members.Single().CountryCode);
        Assert.Single(await context.VoiceIdentities.ToListAsync());
    }

    [Fact]
    public async Task DeleteErasesIdentityHistoryAndSnapshotMembersWithoutReplayingOldObservation()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var server = await Seed(context);
        var time = new Clock();
        var api = (IVoiceApi)new VoiceController(context, time);
        var observation = Observation(time.GetUtcNow().UtcDateTime);
        await api.Observe(server, observation);
        var id = (await context.VoiceIdentities.SingleAsync()).VoiceIdentityId;
        Assert.Equal(HttpStatusCode.OK, (await api.DeleteProfile(id)).StatusCode);
        Assert.Empty(await context.VoiceIdentities.ToListAsync());
        Assert.Empty(await context.VoiceSessions.ToListAsync());
        Assert.Empty((await api.GetPublicSnapshot(server)).Result!.Data!.Members);
        Assert.Equal(HttpStatusCode.Conflict, (await api.Observe(server, observation)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await api.GetProfile(id)).StatusCode);
    }

    [Fact]
    public async Task SessionsAreCountFreeBoundedAndValidateUtcWindow()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var server = await Seed(context);
        var time = new Clock();
        var api = (IVoiceApi)new VoiceController(context, time);
        await api.Observe(server, Observation(time.GetUtcNow().UtcDateTime));
        time.Advance(10);
        await api.Observe(server, Observation(time.GetUtcNow().UtcDateTime) with { Members = [] });
        time.Advance(10);
        await api.Observe(server, Observation(time.GetUtcNow().UtcDateTime));
        var id = (await context.VoiceIdentities.SingleAsync()).VoiceIdentityId;
        var page = (await api.GetSessions(id, takeEntries: 1)).Result!.Data!;
        Assert.True(page.HasMore);
        Assert.Single(page.Items);
        Assert.True(page.Items.Single().BoundariesInferred);
        Assert.Null(page.Items.Single().EndUtc);
        Assert.Equal(HttpStatusCode.BadRequest, (await api.GetSessions(id, takeEntries: 101)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await api.GetSessions(id, fromUtc: DateTime.SpecifyKind(DateTime.Now, DateTimeKind.Unspecified))).StatusCode);
    }

    internal static VoiceObservedMemberDto Member() => new()
    {
        UniqueIdentifier = "uid",
        ConnectionKey = "connection-1",
        ChannelId = 1,
        Nickname = "Voice user"
    };
    internal static VoiceObservationDto Observation(DateTime time) => new()
    {
        ObservedUtc = time,
        Channels = [new VoiceChannelDto { ChannelId = 1, Name = "Lobby", Description = "Admin metadata" }],
        Members = [Member()]
    };
    internal static async Task<Guid> Seed(PortalDbContext context)
    {
        var id = Guid.NewGuid();
        context.GameServers.Add(new GameServer { GameServerId = id, GameType = (int)GameType.TeamSpeak3, Title = "Voice", Hostname = "localhost", BanFileRootPath = "/" });
        await context.SaveChangesAsync();
        return id;
    }
    internal sealed class Clock : TimeProvider
    {
        private DateTimeOffset now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => now;
        public void Advance(int seconds) => now = now.AddSeconds(seconds);
    }
    private sealed class ProjectionClock(DateTimeOffset start) : TimeProvider
    {
        private int reads;
        public override DateTimeOffset GetUtcNow() => ++reads > 2 ? start.AddSeconds(121) : start;
    }
}
