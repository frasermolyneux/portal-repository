using System.Net;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;
using XtremeIdiots.Portal.Repository.Abstractions.Interfaces.V1;
using XtremeIdiots.Portal.Repository.Abstractions.Models.V1.Voice;
using XtremeIdiots.Portal.Repository.Api.Tests.V1.TestHelpers;
using XtremeIdiots.Portal.Repository.DataLib;
using XtremeIdiots.Portal.RepositoryWebApi.Controllers.V1;

namespace XtremeIdiots.Portal.Repository.Api.Tests.V1.Controllers.V1;

[Trait("Category", "SqlIntegration")]
[Collection("SqlServer")]
public sealed class VoiceSqlTests
{
    [Fact]
    public Task ProfileListTranslatesToSqlServerForEveryOrder() =>
        SqlServerTestDatabase.RunAsync(async connectionString =>
        {
            var options = new DbContextOptionsBuilder<PortalDbContext>().UseSqlServer(connectionString).Options;
            await using var context = new PortalDbContext(options);
            var server = await VoiceControllerTests.Seed(context);
            var clock = new VoiceControllerTests.Clock();
            var api = (IVoiceApi)new VoiceController(context, clock);
            await api.Observe(server, VoiceControllerTests.Observation(clock.GetUtcNow().UtcDateTime) with
            {
                Members = [VoiceControllerTests.Member() with { CountryCode = "GB", CountryName = "United Kingdom" }]
            });
            foreach (var order in Enum.GetValues<VoiceProfilesOrder>())
            {
                var row = Assert.Single((await api.GetProfiles(order: order)).Result!.Data!.Items!);
                Assert.Equal("GB", row.CountryCode);
                Assert.Equal(1, row.SessionCount);
            }
            Assert.Single((await api.GetProfiles(VoiceControllerTests.Member().UniqueIdentifier)).Result!.Data!.Items!);

            // A second session with the same start: the country pair must come from one session.
            var first = await context.VoiceSessions.SingleAsync();
            context.VoiceSessions.Add(new VoiceSession
            {
                VoiceSessionId = Guid.NewGuid(),
                VoiceIdentityId = first.VoiceIdentityId,
                GameServerId = first.GameServerId,
                ConnectionKey = "second",
                StartUtc = first.StartUtc,
                LastConfirmedUtc = first.LastConfirmedUtc,
                EndUtc = first.LastConfirmedUtc,
                EndReason = (byte)VoiceSessionEndReason.MissingFromCompleteObservation,
                CountryCode = "DE",
                CountryName = "Germany"
            });
            await context.SaveChangesAsync();
            var tied = Assert.Single((await api.GetProfiles()).Result!.Data!.Items!);
            var latest = (await api.GetSessions(first.VoiceIdentityId, takeEntries: 1)).Result!.Data!.Items[0];
            Assert.Equal((latest.CountryCode, latest.CountryName), (tied.CountryCode, tied.CountryName));
        });

    [Fact]
    public Task MaximumRosterUsesOneIdentityReadAndPreservesExistingSessions() =>
        SqlServerTestDatabase.RunAsync(async connectionString =>
        {
            var reads = new IdentityReads();
            var options = new DbContextOptionsBuilder<PortalDbContext>().UseSqlServer(connectionString).AddInterceptors(reads).Options;
            await using var context = new PortalDbContext(options);
            var server = await VoiceControllerTests.Seed(context);
            var clock = new VoiceControllerTests.Clock();
            var observation = VoiceControllerTests.Observation(clock.GetUtcNow().UtcDateTime) with
            {
                Members = Enumerable.Range(0, 2048).Select(i => VoiceControllerTests.Member() with
                {
                    UniqueIdentifier = $"uid-{i}",
                    ConnectionKey = $"connection-{i}",
                    Order = i
                }).ToList()
            };
            var api = (IVoiceApi)new VoiceController(context, clock);
            Assert.Equal(HttpStatusCode.OK, (await api.Observe(server, observation)).StatusCode);
            reads.Count = 0;
            clock.Advance(1);
            var result = await api.Observe(server, observation with { ObservedUtc = clock.GetUtcNow().UtcDateTime });
            Assert.Equal(HttpStatusCode.OK, result.StatusCode);
            Assert.Equal(2048, result.Result!.Data!.Members.Count);
            Assert.Equal(1, reads.Count);
            Assert.Equal(2048, await context.VoiceIdentities.CountAsync());
            Assert.Equal(2048, await context.VoiceSessions.CountAsync());
        });

    [Fact]
    public Task ConcurrentServersCreateOneExactUidAndReconnectHonoursOpenSessionIndex() =>
        SqlServerTestDatabase.RunAsync(async connectionString =>
        {
            var options = new DbContextOptionsBuilder<PortalDbContext>().UseSqlServer(connectionString).Options;
            await using var setup = new PortalDbContext(options);
            var serverA = await VoiceControllerTests.Seed(setup);
            var serverB = await VoiceControllerTests.Seed(setup);
            var clock = new VoiceControllerTests.Clock();
            var observation = VoiceControllerTests.Observation(clock.GetUtcNow().UtcDateTime);
            await using var contextA = new PortalDbContext(options);
            await using var contextB = new PortalDbContext(options);
            var apiA = (IVoiceApi)new VoiceController(contextA, clock);
            var apiB = (IVoiceApi)new VoiceController(contextB, clock);
            var results = await Task.WhenAll(apiA.Observe(serverA, observation), apiB.Observe(serverB, observation));
            Assert.All(results, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
            Assert.Single(await setup.VoiceIdentities.AsNoTracking().ToListAsync());
            Assert.Equal(2, await setup.VoiceSessions.CountAsync());
            clock.Advance(10);
            var reconnect = observation with
            {
                ObservedUtc = clock.GetUtcNow().UtcDateTime,
                Members = [VoiceControllerTests.Member() with { ConnectionKey = "new-connection" },
                    VoiceControllerTests.Member() with { UniqueIdentifier = "UID", ConnectionKey = "case-sensitive" }]
            };
            Assert.Equal(HttpStatusCode.OK, (await apiA.Observe(serverA, reconnect)).StatusCode);
            Assert.Equal(2, await setup.VoiceIdentities.CountAsync());
            Assert.Equal(3, await setup.VoiceSessions.CountAsync(s => s.EndUtc == null));
            var ended = await setup.VoiceSessions.SingleAsync(s => s.EndUtc != null);
            Assert.Equal((byte)VoiceSessionEndReason.ConnectionChanged, ended.EndReason);
            Assert.Equal(HttpStatusCode.Conflict, (await apiB.Observe(serverA, observation)).StatusCode);
            var identity = await setup.VoiceIdentities.AsNoTracking().SingleAsync(i => i.UniqueIdentifier == "uid");
            Assert.Equal(HttpStatusCode.OK, (await apiA.DeleteProfile(identity.VoiceIdentityId)).StatusCode);
            Assert.DoesNotContain((await apiB.GetSnapshot(serverB)).Result!.Data!.Members, m => m.VoiceIdentityId == identity.VoiceIdentityId);
        });

    private sealed class IdentityReads : DbCommandInterceptor
    {
        public int Count { get; set; }
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("FROM [VoiceIdentities]", StringComparison.Ordinal))
            {
                Count++;
            }
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
