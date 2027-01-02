using System.Net;
using XtremeIdiots.Portal.Repository.Abstractions.Models.V1.Voice;
using XtremeIdiots.Portal.Repository.Api.Client.Testing;

namespace XtremeIdiots.Portal.Repository.Api.Client.Testing.Tests;

public sealed class FakeVoiceApiTests
{
    [Fact]
    public async Task ErasurePreservesUnrelatedPublicSnapshotsAndOnlyRemovesTheKnownProjection()
    {
        var client = new FakeRepositoryApiClient();
        var id = Guid.NewGuid();
        var server = Guid.NewGuid();
        var otherServer = Guid.NewGuid();
        var publicOnlyServer = Guid.NewGuid();
        var erased = new VoicePublicMemberDto { ChannelId = 1, Order = 1, Nickname = "Voice" };
        var retained = erased with { Order = 2 };
        var unrelated = new VoicePublicSnapshotDto { ServerId = otherServer, Revision = 7 };
        var publicOnly = new VoicePublicSnapshotDto { ServerId = publicOnlyServer, Members = [erased] };
        client.VoiceApi.SetProfile(new VoiceProfileDto { VoiceIdentityId = id })
            .SetSnapshot(new VoiceSnapshotDto
            {
                ServerId = server,
                Revision = 1,
                Members = [new VoiceMemberDto { VoiceIdentityId = id, ChannelId = 1, Order = 1, Nickname = "Voice" },
                    new VoiceMemberDto { VoiceIdentityId = Guid.NewGuid(), ChannelId = 1, Order = 1, Nickname = "Voice" },
                    new VoiceMemberDto { VoiceIdentityId = Guid.NewGuid(), ChannelId = 1, Order = 2, Nickname = "Voice" }]
            })
            .SetPublicSnapshot(new VoicePublicSnapshotDto { ServerId = server, Revision = 1, Members = [erased, erased, retained] })
            .SetSnapshot(new VoiceSnapshotDto { ServerId = otherServer, Revision = 7 })
            .SetPublicSnapshot(unrelated)
            .SetPublicSnapshot(publicOnly);

        var api = client.Voice.V1;
        Assert.Equal(HttpStatusCode.OK, (await api.DeleteProfile(id)).StatusCode);
        var affected = (await api.GetPublicSnapshot(server)).Result!.Data!;
        Assert.Equal(2, affected.Revision);
        Assert.Equal(new[] { erased, retained }, affected.Members);
        Assert.Equal(2, (await api.GetSnapshot(server)).Result!.Data!.Members.Count);
        Assert.Same(unrelated, (await api.GetPublicSnapshot(otherServer)).Result!.Data);
        Assert.Same(publicOnly, (await api.GetPublicSnapshot(publicOnlyServer)).Result!.Data);
        Assert.Equal(7, (await api.GetSnapshot(otherServer)).Result!.Data!.Revision);
    }

    [Fact]
    public async Task UploadedIconsAreReadBackWithTheTypeFromTheirBytes()
    {
        var api = new FakeRepositoryApiClient().Voice.V1;
        var server = Guid.NewGuid();

        // A 1x1 GIF header and its CRC32.
        const long iconId = 3206790928;
        byte[] gif = [0x47, 0x49, 0x46, 0x38, 0x39, 0x61, 1, 0, 1, 0];

        await api.PutIcon(server, iconId, new VoiceIconDto { Content = gif, ContentType = "text/html" });

        Assert.Equal("image/gif", (await api.GetIcon(server, iconId)).Result!.Data!.ContentType);
        Assert.Equal(HttpStatusCode.BadRequest, (await api.PutIcon(server, 1, new VoiceIconDto { Content = gif })).StatusCode);
    }

    [Fact]
    public async Task TiedProfilesPageInSqlServerIdentifierOrder()
    {
        var client = new FakeRepositoryApiClient();
        var time = DateTime.UtcNow;
        var lowForGuid = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var lowForSql = Guid.Parse("00000001-0000-0000-0000-000000000001");
        client.VoiceApi.SetProfile(new VoiceProfileDto { VoiceIdentityId = lowForGuid, LastSeenUtc = time })
            .SetProfile(new VoiceProfileDto { VoiceIdentityId = lowForSql, LastSeenUtc = time });
        var page = (await client.Voice.V1.GetProfiles(takeEntries: 1)).Result!.Data!;
        Assert.Equal(lowForSql, Assert.Single(page.Items!).VoiceIdentityId);
    }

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
