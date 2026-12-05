using SavePoint.Entities.Games;
using SavePoint.Entities.Users;

namespace SavePoint.Entities.Steam
{
    /// <summary>A game on a user's linked Steam account, as of their last import.</summary>
    public class SteamLibraryGame : Common.BaseEntity
    {
        public string UserId { get; set; } = string.Empty;
        public ApplicationUser User { get; set; } = null!;

        public Guid GameId { get; set; }
        public Game Game { get; set; } = null!;

        /// <summary>The Steam app id the user owns (what "Play" starts; may differ from Game.SteamAppId for editions).</summary>
        public int SteamAppId { get; set; }

        /// <summary>Total playtime Steam reports, in minutes.</summary>
        public int PlaytimeMinutes { get; set; }

        /// <summary>When Steam says the game was last played (UTC), if ever.</summary>
        public DateTime? LastPlayedAt { get; set; }
    }
}
