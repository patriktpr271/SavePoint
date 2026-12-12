using SavePoint.Common.Dtos.Steam;

namespace SavePoint.BusinessLogic.Services.Interfaces
{
    public enum SteamAchievementsStatus
    {
        Ok,
        /// <summary>The game has no achievements (Steam: "Requested app has no stats").</summary>
        NoAchievements,
        /// <summary>Steam won't share them: the profile's game details are private.</summary>
        Private,
        /// <summary>Steam didn't answer usefully; try again later.</summary>
        Unavailable,
    }

    public record SteamAchievementsResult(SteamAchievementsStatus Status, IReadOnlyList<SteamPlayerAchievement> Achievements);

    /// <summary>Steam Web API calls for achievements. Implemented in the host, which owns the HTTP clients.</summary>
    public interface ISteamStatsClient
    {
        Task<SteamAchievementsResult> GetPlayerAchievementsAsync(string steamId, int appId, CancellationToken ct = default);

        /// <summary>Names, descriptions and icons of a game's achievements (empty if none or unavailable).</summary>
        Task<IReadOnlyList<SteamAchievementDefinition>> GetAchievementSchemaAsync(int appId, CancellationToken ct = default);

        /// <summary>Share of players with each achievement, by API name (empty if unavailable).</summary>
        Task<IReadOnlyDictionary<string, double>> GetGlobalAchievementPercentagesAsync(int appId, CancellationToken ct = default);
    }
}
