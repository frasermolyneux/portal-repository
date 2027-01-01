using System.Net;
using XtremeIdiots.Portal.Repository.Abstractions.Models.V1.Voice;
using XtremeIdiots.Portal.Repository.Api.Client.Testing;

namespace XtremeIdiots.Portal.Repository.Api.Client.Testing.Tests;

public sealed class FakeVoiceApiTests
{
    [Fact]
    public async Task VoiceReadsUseConfiguredDataPaginationErasureAndReset()
    {
        var client = new FakeRepositoryApiClient();
        var id = Guid.NewGuid();
        var server = Guid.NewGuid();
        var time = DateTime.UtcNow;
        client.VoiceApi.SetProfile(new VoiceProfileDto { VoiceIdentityId = id, Nickname = "Voice" },
            [new VoiceSessionDto { VoiceSessionId = Guid.NewGuid(), StartUtc = time, LastConfirmedUtc = time },
             new VoiceSessionDto { VoiceSessionId = Guid.NewGuid(), StartUtc = time.AddMinutes(-1), LastConfirmedUtc = time }])
            .SetSnapshot(new VoiceSnapshotDto { ServerId = server, Members = [new VoiceMemberDto { VoiceIdentityId = id }] });
        var api = client.Voice.V1;
        Assert.Equal("Voice", (await api.GetProfile(id)).Result!.Data!.Nickname);
        var page = (await api.GetSessions(id, takeEntries: 1)).Result!.Data!;
        Assert.True(page.HasMore);
        Assert.Single(page.Items);
        Assert.Equal(HttpStatusCode.BadRequest, (await api.GetSessions(id, takeEntries: 101)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await api.DeleteProfile(id)).StatusCode);
        Assert.Empty((await api.GetSnapshot(server)).Result!.Data!.Members);
        Assert.Equal(HttpStatusCode.NotFound, (await api.GetProfile(id)).StatusCode);
        client.Reset();
        Assert.Equal(HttpStatusCode.NotFound, (await api.GetSnapshot(server)).StatusCode);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => api.GetSnapshot(server, cancellation.Token));
    }
}
