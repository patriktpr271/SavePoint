namespace SavePoint.BusinessLogic.Services.Interfaces
{
    public enum IgdbFallbackStatus { Ok, NotFound, Busy, QuotaExceeded, Unavailable }

    public sealed record IgdbSearchOutcome(IgdbFallbackStatus Status, IReadOnlyList<IgdbSearchHit> Games);

    public sealed record IgdbImportOutcome(IgdbFallbackStatus Status, Guid? GameId);

    /// <summary>
    /// Search results from IGDB for games not in SavePoint yet, and importing the one a visitor picks.
    /// Used when a local search finds few games. Open to anonymous visitors, so it is cached and capped.
    /// </summary>
    public interface IIgdbFallbackService
    {
        /// <summary>
        /// Up to 10 IGDB games matching the term that are not in SavePoint, in IGDB's order.
        /// Adult games are left out unless includeAdult is true.
        /// </summary>
        Task<IgdbSearchOutcome> SearchAsync(string term, bool includeAdult, CancellationToken ct);

        /// <summary>Imports the IGDB game (or finds it, if it is already in SavePoint) and returns its SavePoint id.</summary>
        Task<IgdbImportOutcome> ImportAsync(long igdbId, CancellationToken ct);
    }
}
