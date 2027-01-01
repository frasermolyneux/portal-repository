using XtremeIdiots.Portal.Repository.Abstractions.Constants.V1;

namespace XtremeIdiots.Portal.Repository.Abstractions.Extensions.V1
{
    public static class GameTypeExtensions
    {
        public static bool SupportsGameFeatures(this GameType gameType) =>
            gameType != GameType.Unknown && gameType != GameType.TeamSpeak3 && Enum.IsDefined(gameType);

        /// <summary>
        /// Returns the catalogue owning a game's maps, without changing its server or player identity.
        /// </summary>
        public static GameType GetMapGameType(this GameType gameType) =>
            gameType == GameType.CallOfDuty4x ? GameType.CallOfDuty4 : gameType;

        /// <summary>
        /// Returns games that share compatible maps and map rotations.
        /// </summary>
        public static GameType[] GetCompatibleMapGameTypes(this GameType gameType)
        {
            return gameType is GameType.CallOfDuty4 or GameType.CallOfDuty4x
                ? [GameType.CallOfDuty4, GameType.CallOfDuty4x]
                : [gameType];
        }

        public static GameType ToGameType(this string gameType)
        {
            return Enum.Parse<GameType>(gameType);
        }

        public static string DisplayName(this GameType gameType)
        {
            return gameType switch
            {
                GameType.CallOfDuty2 => "Call of Duty 2",
                GameType.CallOfDuty4 => "Call of Duty 4",
                GameType.CallOfDuty4x => "Call of Duty 4x",
                GameType.CallOfDuty5 => "Call of Duty 5",
                GameType.TeamSpeak3 => "TeamSpeak 3",
                _ => gameType.ToString()
            };
        }

        public static string ShortDisplayName(this GameType gameType)
        {
            return gameType switch
            {
                GameType.CallOfDuty2 => "COD2",
                GameType.CallOfDuty4 => "COD4",
                GameType.CallOfDuty5 => "COD5",
                GameType.TeamSpeak3 => "TS3",
                _ => gameType.ToString()
            };
        }
    }
}
