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
}
