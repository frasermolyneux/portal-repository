using System.Data.SqlTypes;
using System.Net;
using Microsoft.EntityFrameworkCore;
using XtremeIdiots.Portal.Repository.Abstractions.Constants.V1;
using XtremeIdiots.Portal.Repository.Abstractions.Interfaces.V1;
using XtremeIdiots.Portal.Repository.Abstractions.Models.V1.Playtime;
using XtremeIdiots.Portal.Repository.Api.Tests.V1.TestHelpers;
using XtremeIdiots.Portal.Repository.DataLib;
using XtremeIdiots.Portal.RepositoryWebApi.Controllers.V1;
using Xunit;

namespace XtremeIdiots.Portal.Repository.Api.Tests.V1.Controllers.V1;

public class PlaytimeLeaderboardTests
{
    [Fact]
    public async Task InMemory_RanksAllRecordedSegments()
    {
        await using var context = DbContextHelper.CreateInMemoryContext();
        await AssertLeaderboard(context);
    }

    [Fact]
    [Trait("Category", "SqlIntegration")]
    public Task SqlServer_RanksAllRecordedSegments() =>
        SqlServerTestDatabase.RunAsync(async connectionString =>
        {
            await using var context = new PortalDbContext(new DbContextOptionsBuilder<PortalDbContext>()
                .UseSqlServer(connectionString).Options);
            await AssertLeaderboard(context);
        });

    private static async Task AssertLeaderboard(PortalDbContext context)
    {
        var api = (IPlaytimeApi)new PlaytimeController(context);
        Assert.Equal(HttpStatusCode.BadRequest, (await api.GetLeaderboard(0)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await api.GetLeaderboard(101)).StatusCode);
        var empty = (await api.GetLeaderboard()).Result!.Data!;
        Assert.Empty(empty.Entries);
        Assert.Null(empty.DataThroughUtc);
        Assert.Equal("unknown", empty.TrackingCoverage);

        var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var servers = Enumerable.Range(0, 2).Select(_ => new GameServer
        {
            GameServerId = Guid.NewGuid(),
            Title = "Server",
            Hostname = "host",
            BanFileRootPath = "",
            GameType = (int)GameType.CallOfDuty4
        }).ToArray();
        var players = Enumerable.Range(0, 5).Select(i => new Player
        {
            PlayerId = Guid.NewGuid(),
            Username = i == 0 ? null : $"player-{i}",
            GameType = (int)GameType.CallOfDuty4,
            FirstSeen = start,
            LastSeen = start
        }).ToArray();
        context.AddRange(servers);
        context.AddRange(players);
        var runs = servers.Select(s => new ServerMapRun
        {
            RunId = Guid.NewGuid(),
            ServerId = s.GameServerId,
            GameType = s.GameType,
            StartUtc = start
        }).ToArray();
        context.AddRange(runs);

        void AddSegment(int player, int server, bool? isBot, int milliseconds, bool unknownMap = false)
        {
            var session = new PlayerSession
            {
                SessionId = Guid.NewGuid(),
                PlayerId = players[player].PlayerId,
                ServerId = servers[server].GameServerId,
                GameType = (int)GameType.CallOfDuty4,
                IsBot = isBot,
                StartUtc = start,
                LastConfirmedUtc = start.AddMilliseconds(milliseconds),
                EndUtc = start.AddMilliseconds(milliseconds)
            };
            context.PlayerSessions.Add(session);
            context.PlayerSessionMapSegments.Add(new PlayerSessionMapSegment
            {
                SegmentId = Guid.NewGuid(),
                SessionId = session.SessionId,
                MapRunId = unknownMap ? null : runs[server].RunId,
                UnknownMap = unknownMap,
                StartUtc = start,
                EndUtc = start.AddMilliseconds(milliseconds)
            });
        }

        AddSegment(0, 0, false, 1600);
        AddSegment(0, 1, null, 600);
        AddSegment(0, 0, true, 100000);
        AddSegment(0, 0, false, 100000, true);
        AddSegment(1, 0, false, 2900);
        AddSegment(2, 1, false, 2000);
        AddSegment(3, 0, true, 100000);
        AddSegment(4, 1, false, 3000);
        context.PlaytimeObservations.AddRange(
            new PlaytimeObservation
            {
                ObservationId = Guid.NewGuid(),
                ServerId = servers[0].GameServerId,
                EventUtc = start.AddSeconds(5),
                ReceivedUtc = start.AddSeconds(5),
                PayloadHash = new byte[32],
                Outcome = (byte)PlaytimeObservationOutcome.Accepted
            },
            new PlaytimeObservation
            {
                ObservationId = Guid.NewGuid(),
                ServerId = servers[1].GameServerId,
                EventUtc = start.AddSeconds(10),
                ReceivedUtc = start.AddSeconds(10),
                PayloadHash = new byte[32],
                Outcome = (byte)PlaytimeObservationOutcome.Rejected
            });
        await context.SaveChangesAsync();

        var result = (await api.GetLeaderboard(2)).Result!.Data!;
        var expectedIds = new[] { players[4].PlayerId }
            .Concat(players.Take(3).Select(x => x.PlayerId).OrderBy(x => new SqlGuid(x)).Take(1)).ToArray();
        Assert.Equal(expectedIds, result.Entries.Select(x => x.PlayerId));
        Assert.Equal(new long[] { 3, 2 }, result.Entries.Select(x => x.MeasuredSeconds));
        var all = (await api.GetLeaderboard(100)).Result!.Data!;
        Assert.Equal(4, all.Entries.Count);
        Assert.Equal(start.AddSeconds(5), all.DataThroughUtc);
        Assert.Equal(DateTimeKind.Utc, all.DataThroughUtc!.Value.Kind);
        var mixed = Assert.Single(all.Entries, x => x.PlayerId == players[0].PlayerId);
        Assert.Null(mixed.Username);
        Assert.Equal(0, mixed.UnclassifiedPlayerSeconds);
        Assert.False(mixed.HumanOnlyCoverage);
        Assert.True(Assert.Single(all.Entries, x => x.PlayerId == players[1].PlayerId).HumanOnlyCoverage);
    }
}
