using SavePoint.Entities.Games;
using SavePoint.Entities.Users;

namespace SavePoint.Entities.Psn
{
    /// <summary>A game on a user's linked PlayStation account, as of their last import. Unmatched rows have no GameId.</summary>
    public class PsnLibraryGame : Common.BaseEntity
    {
        public string UserId { get; set; } = string.Empty;
        public ApplicationUser User { get; set; } = null!;

        /// <summary>The catalogue game this row was matched to; null while unmatched or after the game was deleted.</summary>
        public Guid? GameId { get; set; }
        public Game? Game { get; set; }

        /// <summary>Trophy set id (e.g. NPWR12345_00); null for titles without trophies.</summary>
        public string? NpCommunicationId { get; set; }

        public string Name { get; set; } = string.Empty;

        public string? IconUrl { get; set; }

        /// <summary>PS3, PS4, PS5 or PSVITA.</summary>
        public string Platform { get; set; } = string.Empty;

        /// <summary>Trophy service name (trophy or trophy2).</summary>
        public string? NpServiceName { get; set; }

        /// <summary>Overall trophy progress in percent; null when unknown.</summary>
        public int? TrophyProgress { get; set; }

        public int? EarnedPlatinum { get; set; }
        public int? EarnedGold { get; set; }
        public int? EarnedSilver { get; set; }
        public int? EarnedBronze { get; set; }

        public int? DefinedPlatinum { get; set; }
        public int? DefinedGold { get; set; }
        public int? DefinedSilver { get; set; }
        public int? DefinedBronze { get; set; }

        /// <summary>When the trophy progress last changed on PlayStation (UTC).</summary>
        public DateTime? TrophiesUpdatedAt { get; set; }

        /// <summary>Played titles (PlayStation title ids) belonging to this row; playtime is summed from these.</summary>
        public ICollection<PsnLibraryTitle> Titles { get; set; } = new List<PsnLibraryTitle>();
    }
}
