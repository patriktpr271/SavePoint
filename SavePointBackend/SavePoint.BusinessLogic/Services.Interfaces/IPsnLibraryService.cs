using System.ComponentModel;
using Hangfire;
using SavePoint.Common.Dtos.Psn;

namespace SavePoint.BusinessLogic.Services.Interfaces
{
    public enum PsnLinkOutcome
    {
        Linked,
        NotFound,
        /// <summary>Both the trophies and the played games are private.</summary>
        Private,
        /// <summary>PSN is not configured, rate limited or not answering.</summary>
        Unavailable,
    }

    public interface IPsnLibraryService
    {
        Task<PsnStatusDto> GetStatusAsync(string userId);

        /// <summary>Looks the player up by online id, stores the link and queues the first import.</summary>
        Task<PsnLinkOutcome> LinkAsync(string userId, string onlineId);

        /// <summary>Clears the link and the user's PlayStation library.</summary>
        Task UnlinkAsync(string userId);

        /// <summary>Queues an import. False when not linked or the last import was under 10 minutes ago.</summary>
        Task<bool> RequestImportAsync(string userId);

        /// <summary>
        /// Background job: reads the player's trophies and played games from PSN and replaces the library.
        /// Throws (so Hangfire retries) when PSN does not answer; the stored library is then left as it was.
        /// </summary>
        [Queue("import")]
        [AutomaticRetry(Attempts = 2)]
        [DisplayName("Import PlayStation library for a user")]
        Task ImportAsync(string userId);

        /// <summary>
        /// Background job after an import: brings the player's games that aren't in the catalogue in from IGDB
        /// (by title id, then by exact name among PlayStation games) and points their rows at them.
        /// </summary>
        [Queue("import")]
        [AutomaticRetry(Attempts = 1)]
        [DisplayName("Import a user's missing PlayStation games")]
        Task ImportMissingGamesAsync(string userId);

        Task<List<PsnLibraryCardDto>> GetLibraryAsync(string userId);

        /// <summary>The trophy lists of one game, read live from PSN (cached for 10 minutes).</summary>
        Task<PsnGameTrophiesDto> GetGameTrophiesAsync(string userId, Guid gameId, CancellationToken ct = default);
    }
}
