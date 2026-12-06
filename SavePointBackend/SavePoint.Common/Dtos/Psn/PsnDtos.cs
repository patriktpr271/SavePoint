using SavePoint.Common.Dtos.Games;

namespace SavePoint.Common.Dtos.Psn
{
    public enum PsnStatus
    {
        Ok,
        NotFound,
        /// <summary>The player's trophies or profile are not shared.</summary>
        Private,
        /// <summary>No NPSSO configured, our token was rejected, or Sony didn't answer usefully.</summary>
        Unavailable,
        RateLimited,
    }

    public record PsnResult<T>(PsnStatus Status, T? Value);

    public record PsnProfile(string AccountId, string OnlineId, string? AvatarUrl);

    public record PsnTrophyCounts(int Platinum, int Gold, int Silver, int Bronze);

    public record PsnTrophySummary(int TrophyLevel, int Progress, int Tier, PsnTrophyCounts Earned);

    public record PsnTrophyTitle(
        string NpCommunicationId,
        string NpServiceName,
        string Name,
        string? IconUrl,
        string Platform,
        int Progress,
        PsnTrophyCounts Earned,
        PsnTrophyCounts Defined,
        DateTime? LastUpdatedAt);

    public record PsnPlayedTitle(
        string TitleId,
        string Name,
        string? ImageUrl,
        string Platform,
        int? PlaytimeMinutes,
        DateTime? LastPlayedAt);

    public record PsnTrophy(
        int Id,
        string Name,
        string? Description,
        string? IconUrl,
        string Grade,
        bool Hidden,
        bool Earned,
        DateTime? EarnedAt,
        double? EarnedRate);

    /// <summary>One card in the user's PlayStation library: a catalogue game (or an unmatched title) with merged PSN data.</summary>
    public class PsnLibraryCardDto
    {
        public Guid? GameId { get; set; }
        public GameCardDto? Game { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? IconUrl { get; set; }
        public IReadOnlyList<string> Platforms { get; set; } = Array.Empty<string>();
        public int? TrophyProgress { get; set; }
        public bool Platinum { get; set; }
        public int? PlaytimeMinutes { get; set; }
        public DateTime? LastPlayedAt { get; set; }
    }

    public class PsnStatusDto
    {
        public bool Linked { get; set; }
        public string? OnlineId { get; set; }
        public string? AvatarUrl { get; set; }
        public PsnTrophySummary? Trophies { get; set; }
        public bool TrophiesVisible { get; set; }
        public bool HistoryVisible { get; set; }
        public DateTime? LastImportAt { get; set; }
        public bool ImportAvailable { get; set; }
        public int Games { get; set; }
        public int InCatalogue { get; set; }
    }

    public class PsnLinkRequestDto
    {
        public string OnlineId { get; set; } = string.Empty;
    }

    public class PsnTrophyListDto
    {
        public string Platform { get; set; } = string.Empty;
        public int? Progress { get; set; }
        public bool Unavailable { get; set; }
        public IReadOnlyList<PsnTrophy> Trophies { get; set; } = Array.Empty<PsnTrophy>();
    }

    public class PsnGameTrophiesDto
    {
        public bool InLibrary { get; set; }
        public IReadOnlyList<PsnTrophyListDto> Lists { get; set; } = Array.Empty<PsnTrophyListDto>();
    }
}
