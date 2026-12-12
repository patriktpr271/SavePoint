using Microsoft.Extensions.Caching.Memory;
using SavePoint.BusinessLogic.Services.Interfaces;

namespace SavePoint.BusinessLogic.Services.Igdb
{
    /// <summary>
    /// IGDB search results by term for an hour, at most 1,000 terms. Singleton; its own cache, so the size
    /// limit doesn't apply to the app's shared IMemoryCache.
    /// </summary>
    public sealed class IgdbSearchCache : IDisposable
    {
        private static readonly TimeSpan Lifetime = TimeSpan.FromHours(1);
        private readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = 1000 });

        public bool TryGet(string key, out IReadOnlyList<IgdbSearchHit> hits)
        {
            if (_cache.TryGetValue(key, out IReadOnlyList<IgdbSearchHit>? found) && found != null)
            {
                hits = found;
                return true;
            }
            hits = Array.Empty<IgdbSearchHit>();
            return false;
        }

        public void Set(string key, IReadOnlyList<IgdbSearchHit> hits) =>
            _cache.Set(key, hits, new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = Lifetime });

        public void Dispose() => _cache.Dispose();
    }
}
