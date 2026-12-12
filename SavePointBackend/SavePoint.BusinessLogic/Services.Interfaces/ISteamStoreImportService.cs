namespace SavePoint.BusinessLogic.Services.Interfaces
{
    public interface ISteamStoreImportService
    {
        /// <summary>
        /// Creates games from Steam's store data for app ids that IGDB doesn't know. Only Steam apps of type
        /// "game"; DLC, demos, tools and soundtracks are skipped. Stops early (without failing) when Steam
        /// rate-limits. Returns the number of games created.
        /// </summary>
        Task<int> ImportFromSteamStoreAsync(IReadOnlyCollection<int> steamAppIds, CancellationToken ct = default);

        /// <summary>
        /// Re-reads Steam's store data for games that only Steam knows (no IGDB id) and sets IsAdult from their
        /// content descriptors. Never clears the flag. Stops early when Steam rate-limits. Returns the number newly flagged.
        /// </summary>
        Task<int> BackfillAdultFlagsAsync(CancellationToken ct = default);
    }
}
