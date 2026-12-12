using SavePoint.Common.Dtos.Steam;

namespace SavePoint.BusinessLogic.Services.Interfaces
{
    /// <summary>Steam's public store data. Implemented in the host, which owns the HTTP clients.</summary>
    public interface ISteamStoreClient
    {
        /// <summary>
        /// Store details for one app, or null when Steam has none (removed or region-locked apps).
        /// Throws <see cref="SteamRateLimitedException"/> when Steam asks us to slow down.
        /// </summary>
        Task<SteamAppDetails?> GetAppDetailsAsync(int appId, CancellationToken ct = default);
    }

    public class SteamRateLimitedException : Exception
    {
        public SteamRateLimitedException() : base("Steam's store API rate limit was hit.") { }
    }
}
