using System.Net;
using Microsoft.EntityFrameworkCore;
using Xunit;
using XtremeIdiots.Portal.Repository.Abstractions.Interfaces.V1;
using XtremeIdiots.Portal.Repository.Abstractions.Models.V1.Voice;
using XtremeIdiots.Portal.Repository.Api.Tests.V1.TestHelpers;
using XtremeIdiots.Portal.Repository.Api.V1.Services;
using XtremeIdiots.Portal.Repository.DataLib;
using XtremeIdiots.Portal.RepositoryWebApi.Controllers.V1;

namespace XtremeIdiots.Portal.Repository.Api.Tests.V1.Controllers.V1;

public sealed class VoiceIconTests
{
    // Signature and IHDR of a 16x16 PNG, and its CRC32.
    private static readonly byte[] Png = Convert.FromHexString("89504E470D0A1A0A0000000D494844520000001000000010");
    private const long PngId = 3499321903;

    [Fact]
    public async Task IconIdsAreExposedOnlyOnceTheImageIsStored()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var server = await VoiceControllerTests.Seed(context);
        var time = new VoiceControllerTests.Clock();
        var api = (IVoiceApi)new VoiceController(context, time);
        var observation = VoiceControllerTests.Observation(time.GetUtcNow().UtcDateTime) with
        {
            Channels = [new VoiceChannelDto { ChannelId = 1, Name = "Lobby", IconId = PngId }]
        };

        var observed = (await api.Observe(server, observation)).Result!.Data!;
        Assert.Equal([PngId], observed.MissingIconIds);
        Assert.Null(observed.Channels.Single().IconId);
        Assert.Null((await api.GetPublicSnapshot(server)).Result!.Data!.Channels.Single().IconId);

        Assert.Equal(HttpStatusCode.OK, (await api.PutIcon(server, PngId, new VoiceIconDto { Content = Png })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await api.PutIcon(server, PngId, new VoiceIconDto { Content = Png })).StatusCode);

        Assert.Equal(PngId, (await api.GetPublicSnapshot(server)).Result!.Data!.Channels.Single().IconId);
        var icon = (await api.GetIcon(server, PngId)).Result!.Data!;
        Assert.Equal("image/png", icon.ContentType);
        Assert.Equal(Png, icon.Content);
        time.Advance(10);
        Assert.Empty((await api.Observe(server, observation with { ObservedUtc = time.GetUtcNow().UtcDateTime })).Result!.Data!.MissingIconIds);
        Assert.Equal(HttpStatusCode.NotFound, (await api.PutIcon(Guid.NewGuid(), PngId, new VoiceIconDto { Content = Png })).StatusCode);
    }

    [Fact]
    public async Task FullStoreEvictsOnlyUnusedIcons()
    {
        using var context = DbContextHelper.CreateInMemoryContext();
        var server = await VoiceControllerTests.Seed(context);
        context.VoiceIcons.AddRange(Enumerable.Range(1, 256).Select(id => new VoiceIcon
        {
            GameServerId = server,
            IconId = id,
            ContentType = "image/png",
            Content = [1]
        }));
        await context.SaveChangesAsync();
        var time = new VoiceControllerTests.Clock();
        var api = (IVoiceApi)new VoiceController(context, time);
        await api.Observe(server, VoiceControllerTests.Observation(time.GetUtcNow().UtcDateTime) with
        {
            Channels = [new VoiceChannelDto { ChannelId = 1, Name = "Lobby", IconId = 7 }]
        });

        Assert.Equal(HttpStatusCode.OK, (await api.PutIcon(server, PngId, new VoiceIconDto { Content = Png })).StatusCode);
        Assert.Equal([7, PngId], await context.VoiceIcons.Select(i => i.IconId).OrderBy(id => id).ToListAsync());
    }

    [Theory]
    [InlineData("<svg xmlns='http://www.w3.org/2000/svg'/>")]
    [InlineData("not an image")]
    public void RejectsOtherContent(string text) => Assert.False(Validate(System.Text.Encoding.UTF8.GetBytes(text)));

    [Fact]
    public void ChecksChecksumSizeAndHeaderDimensions()
    {
        Assert.True(VoiceIconImage.TryValidate(PngId, Png, out _));
        Assert.False(VoiceIconImage.TryValidate(PngId + 1, Png, out _));
        Assert.True(Validate([.. "GIF89a"u8, 128, 0, 128, 0]));
        Assert.False(Validate([.. "GIF89a"u8, 129, 0, 16, 0]));
        Assert.True(Validate([0xFF, 0xD8, 0xFF, 0xE0, 0, 4, 0, 0, 0xFF, 0xC0, 0, 11, 8, 0, 16, 0, 16]));
        Assert.False(Validate([0xFF, 0xD8, 0xFF, 0xE0, 0, 4, 0, 0]));
        var oversized = new byte[VoiceIconImage.MaxBytes + 1];
        Png.CopyTo(oversized, 0);
        Assert.False(Validate(oversized));
    }

    private static bool Validate(byte[] content) =>
        VoiceIconImage.TryValidate(VoiceIconImage.Crc32(content), content, out _);
}
