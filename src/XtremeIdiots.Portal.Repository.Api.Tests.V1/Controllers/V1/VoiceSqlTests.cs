using System.Net;
using Microsoft.EntityFrameworkCore;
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
}
