using SavePoint.Common.Dtos.Psn;

namespace SavePoint.BusinessLogic.Services.Interfaces
{
    /// <summary>
    /// PlayStation Network calls (unofficial endpoints) made with SavePoint's own PSN account.
    /// Implemented in the host, which owns the HTTP client and the NPSSO.
    /// </summary>
    public interface IPsnClient
    {
        /// <summary>False when no NPSSO is configured; every call then returns Unavailable without calling Sony.</summary>
        bool Available { get; }

        Task<PsnResult<PsnProfile>> FindProfileAsync(string onlineId, CancellationToken ct = default);

        Task<PsnResult<PsnTrophySummary>> GetTrophySummaryAsync(string accountId, CancellationToken ct = default);

        /// <summary>All of the player's trophy titles (all pages, at most 2,000).</summary>
        Task<PsnResult<IReadOnlyList<PsnTrophyTitle>>> GetTrophyTitlesAsync(string accountId, CancellationToken ct = default);

        /// <summary>PS4/PS5 games the player has played (all pages, at most 2,000).</summary>
        Task<PsnResult<IReadOnlyList<PsnPlayedTitle>>> GetPlayedTitlesAsync(string accountId, CancellationToken ct = default);

        /// <summary>Maps game title ids (CUSA/PPSA...) to trophy set ids (NpCommunicationId); unknown titles are left out.</summary>
        Task<PsnResult<IReadOnlyDictionary<string, string>>> GetTrophyListIdsAsync(string accountId, IReadOnlyCollection<string> titleIds, CancellationToken ct = default);

        /// <summary>A trophy set's definitions joined with the player's earned state.</summary>
        Task<PsnResult<IReadOnlyList<PsnTrophy>>> GetTitleTrophiesAsync(string accountId, string npCommunicationId, string npServiceName, CancellationToken ct = default);
    }
}
