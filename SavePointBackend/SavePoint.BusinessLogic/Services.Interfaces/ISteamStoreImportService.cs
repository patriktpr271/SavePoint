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
    }
}
