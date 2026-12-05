using SavePoint.Common.Dtos.Steam;

namespace SavePoint.BusinessLogic.Services.Interfaces
{
    public interface ISteamLibraryService
    {
        /// <summary>
        /// Adds the catalogue games among <paramref name="ownedAppIds"/> to the user's "Steam library" list.
        /// Only adds: games no longer owned stay until the user removes them.
        /// </summary>
        Task<SteamImportResultDto> ImportOwnedGamesAsync(string userId, IReadOnlyCollection<int> ownedAppIds);
    }
}
