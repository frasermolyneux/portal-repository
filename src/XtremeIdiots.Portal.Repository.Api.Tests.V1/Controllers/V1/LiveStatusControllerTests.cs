using System.Net;

using Moq;
using Xunit;

using XtremeIdiots.Portal.Repository.Abstractions.Constants.V1;
using XtremeIdiots.Portal.Repository.Abstractions.Interfaces.V1;
using XtremeIdiots.Portal.Repository.Abstractions.Models.V1.LiveStatus;
using XtremeIdiots.Portal.Repository.Abstractions.Models.V1.Players;
using XtremeIdiots.Portal.Repository.Api.V1.TableStorage;
using XtremeIdiots.Portal.RepositoryWebApi.Controllers.V1;

namespace XtremeIdiots.Portal.Repository.Api.Tests.V1.Controllers.V1;

[Trait("Category", "Unit")]
public class LiveStatusControllerTests
{
    [Fact]
    public async Task SetGameServerLiveStatus_MapsStatusAndPlayersToStoreEntities()
    {
        var serverId = Guid.NewGuid();
        var playerId = Guid.NewGuid();
        var connectedAtUtc = DateTime.UtcNow;
        var store = new Mock<ILiveStatusStore>();
        GameServerLiveStatusEntity? savedStatus = null;
        List<GameServerLivePlayerEntity>? savedPlayers = null;

        store
            .Setup(x => x.SetServerLiveStatusAsync(serverId, It.IsAny<GameServerLiveStatusEntity>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, GameServerLiveStatusEntity, CancellationToken>((_, entity, _) => savedStatus = entity)
            .Returns(Task.CompletedTask);
        store
            .Setup(x => x.SetLivePlayersAsync(serverId, It.IsAny<List<GameServerLivePlayerEntity>>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, List<GameServerLivePlayerEntity>, CancellationToken>((_, players, _) => savedPlayers = players)
            .Returns(Task.CompletedTask);

        var dto = new SetGameServerLiveStatusDto
        {
            Title = "Main server",
            Map = "mp_crash",
            Mod = "stock",
            GameType = GameType.CallOfDuty4x,
            MaxPlayers = 24,
            CurrentPlayers = 1,
            Players =
            [
                new CreateLivePlayerDto
                {
                    Name = "Player",
                    Score = 12,
                    Ping = 42,
                    Num = 0,
                    Rate = 25000,
                    Team = "allies",
                    Time = TimeSpan.FromMinutes(3),
                    IpAddress = "192.0.2.1",
                    ConnectedAtUtc = connectedAtUtc,
                    GameType = GameType.CallOfDuty4x,
                    PlayerId = playerId
                }
            ]
        };

        var result = await ((ILiveStatusApi)new LiveStatusController(store.Object)).SetGameServerLiveStatus(serverId, dto);

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        Assert.NotNull(savedStatus);
        Assert.Equal("Main server", savedStatus!.Title);
        Assert.Equal("mp_crash", savedStatus.Map);
        Assert.Equal("stock", savedStatus.Mod);
        Assert.Equal((int)GameType.CallOfDuty4x, savedStatus.GameType);
        Assert.Equal(24, savedStatus.MaxPlayers);
        Assert.Equal(1, savedStatus.CurrentPlayers);

        var savedPlayer = Assert.Single(savedPlayers!);
        Assert.Equal(playerId, savedPlayer.PlayerId);
        Assert.Equal("Player", savedPlayer.Name);
        Assert.Equal(12, savedPlayer.Score);
        Assert.Equal(42, savedPlayer.Ping);
        Assert.Equal(0, savedPlayer.Num);
        Assert.Equal(25000, savedPlayer.Rate);
        Assert.Equal("allies", savedPlayer.Team);
        Assert.Equal(TimeSpan.FromMinutes(3).ToString(), savedPlayer.Time);
        Assert.Equal("192.0.2.1", savedPlayer.IpAddress);
        Assert.Equal(connectedAtUtc, savedPlayer.ConnectedAtUtc);
        Assert.Equal((int)GameType.CallOfDuty4x, savedPlayer.GameType);
    }

    [Fact]
    public async Task SetGameServerLiveStatus_WithNoPlayersClearsStoredPlayers()
    {
        var serverId = Guid.NewGuid();
        var store = new Mock<ILiveStatusStore>();

        var result = await ((ILiveStatusApi)new LiveStatusController(store.Object))
            .SetGameServerLiveStatus(serverId, new SetGameServerLiveStatusDto());

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        store.Verify(
            x => x.SetLivePlayersAsync(
                serverId,
                It.Is<List<GameServerLivePlayerEntity>>(players => players.Count == 0),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task GetGameServerLiveStatus_WhenStoreHasNoStatus_ReturnsNotFound()
    {
        var store = new Mock<ILiveStatusStore>();
        store
            .Setup(x => x.GetServerLiveStatusAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((GameServerLiveStatusDto?)null);

        var result = await ((ILiveStatusApi)new LiveStatusController(store.Object))
            .GetGameServerLiveStatus(Guid.NewGuid());

        Assert.Equal(HttpStatusCode.NotFound, result.StatusCode);
    }
}
