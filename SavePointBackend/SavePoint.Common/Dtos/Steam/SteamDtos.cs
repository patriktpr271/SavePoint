namespace SavePoint.Common.Dtos.Steam
{
    /// <summary>The signed-in user's Steam link, for the profile page.</summary>
    public class SteamStatusDto
    {
        public bool Linked { get; set; }
        public string? SteamId { get; set; }
        public string? ProfileUrl { get; set; }
        public DateTime? LastImportAt { get; set; }

        /// <summary>False when the server has no Steam Web API key: linking works, importing doesn't.</summary>
        public bool ImportAvailable { get; set; }
    }

    public class SteamImportResultDto
    {
        /// <summary>Games on the Steam account.</summary>
        public int Owned { get; set; }

        /// <summary>Owned games that SavePoint has in its catalogue.</summary>
        public int Matched { get; set; }

        /// <summary>Games new in the user's Steam library on SavePoint after this import.</summary>
        public int Added { get; set; }

        /// <summary>Owned games not in the catalogue yet, being looked up on IGDB in the background.</summary>
        public int LookingUp { get; set; }
    }
}

namespace SavePoint.Common.Dtos.Steam
{
    /// <summary>What Steam's store says about an app (store.steampowered.com/api/appdetails), as SavePoint uses it.</summary>
    public class SteamAppDetails
    {
        public int AppId { get; set; }

        /// <summary>Steam's app type: "game", "dlc", "demo", "music", "video", "tool"…</summary>
        public string Type { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;

        /// <summary>Plain text (HTML removed).</summary>
        public string? ShortDescription { get; set; }

        /// <summary>Portrait library image if Steam has one, otherwise the wide store header.</summary>
        public string? CoverUrl { get; set; }

        /// <summary>Null when Steam gives no usable date ("Coming soon", "Q3 2027"…).</summary>
        public DateTime? ReleaseDate { get; set; }

        public List<string> Developers { get; set; } = new();
        public List<string> Publishers { get; set; } = new();

        /// <summary>Steam genre names in English ("Action", "RPG", "Indie"…).</summary>
        public List<string> Genres { get; set; } = new();
        public bool Windows { get; set; }
        public bool Mac { get; set; }
        public bool Linux { get; set; }

        /// <summary>Steam's content descriptor ids (1 some nudity, 2 violence, 3 adult only sexual content, 4 frequent nudity or sexual content, 5 general mature).</summary>
        public List<int> ContentDescriptorIds { get; set; } = new();
    }
}

namespace SavePoint.Common.Dtos.Steam
{
    /// <summary>One game from a Steam account's library, as GetOwnedGames reports it.</summary>
    public class SteamOwnedGame
    {
        public int AppId { get; set; }
        public int PlaytimeMinutes { get; set; }
        public int Playtime2WeeksMinutes { get; set; }
        public DateTime? LastPlayedAt { get; set; }
    }

    public class SteamLibraryEntryDto
    {
        public SavePoint.Common.Dtos.Games.GameCardDto Game { get; set; } = new();

        /// <summary>The app id the user owns: "Play" starts this one.</summary>
        public int SteamAppId { get; set; }
        public int PlaytimeMinutes { get; set; }
        public int Playtime2WeeksMinutes { get; set; }
        public DateTime? LastPlayedAt { get; set; }
        public int? AchievementsUnlocked { get; set; }
        public int? AchievementsTotal { get; set; }
    }

    /// <summary>A player's achievement state for one game, as Steam reports it.</summary>
    public class SteamPlayerAchievement
    {
        public string ApiName { get; set; } = string.Empty;
        public bool Achieved { get; set; }
        public DateTime? UnlockedAt { get; set; }
    }

    /// <summary>An achievement's definition (name, icons) from the game's schema.</summary>
    public class SteamAchievementDefinition
    {
        public string ApiName { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string? IconUrl { get; set; }
        public string? IconGrayUrl { get; set; }
        public bool Hidden { get; set; }
    }

    public class SteamAchievementDto
    {
        public string Name { get; set; } = string.Empty;
        /// <summary>Null for hidden achievements that aren't unlocked yet.</summary>
        public string? Description { get; set; }
        public string? IconUrl { get; set; }
        public bool Unlocked { get; set; }
        public DateTime? UnlockedAt { get; set; }
        /// <summary>Share of all Steam players who have it (0–100), if Steam reports it.</summary>
        public double? GlobalPercent { get; set; }
    }

    /// <summary>The signed-in user's Steam stats for one game (game details window).</summary>
    public class SteamGameStatsDto
    {
        public bool InLibrary { get; set; }
        public int SteamAppId { get; set; }
        public int PlaytimeMinutes { get; set; }
        public int Playtime2WeeksMinutes { get; set; }
        public DateTime? LastPlayedAt { get; set; }
        public int? AchievementsUnlocked { get; set; }
        public int? AchievementsTotal { get; set; }
        /// <summary>Unlocked first (newest first), then locked by rarity. Empty when the game has none.</summary>
        public List<SteamAchievementDto> Achievements { get; set; } = new();
        /// <summary>True when Steam wouldn't give achievements (private profile or Steam unavailable).</summary>
        public bool AchievementsUnavailable { get; set; }
    }
}
