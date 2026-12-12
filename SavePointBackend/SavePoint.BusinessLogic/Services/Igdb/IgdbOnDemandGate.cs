namespace SavePoint.BusinessLogic.Services.Igdb
{
    /// <summary>Limits for IGDB calls made on behalf of visitors (config section RateLimit, keys Igdb*).</summary>
    public sealed class IgdbOnDemandOptions
    {
        /// <summary>IGDB calls for visitors at once, site-wide. IGDB allows 4 requests a second, shared with the sync jobs.</summary>
        public int Concurrency { get; init; } = 2;

        /// <summary>How long a request waits for a free slot before giving up.</summary>
        public TimeSpan SlotWait { get; init; } = TimeSpan.FromSeconds(5);

        /// <summary>New games visitors may import per UTC day, site-wide.</summary>
        public int ImportsPerDay { get; init; } = 500;
    }

    /// <summary>
    /// Site-wide gate for visitor-triggered IGDB calls: a few at a time, and a daily cap on imports.
    /// Singleton, so the limits hold across requests.
    /// </summary>
    public sealed class IgdbOnDemandGate
    {
        private readonly SemaphoreSlim _slots;
        private readonly IgdbOnDemandOptions _options;
        private readonly TimeProvider _time;
        private readonly object _dayLock = new();
        private DateOnly _day;
        private int _importsToday;

        public IgdbOnDemandGate(IgdbOnDemandOptions options, TimeProvider time)
        {
            _options = options;
            _time = time;
            _slots = new SemaphoreSlim(Math.Max(1, options.Concurrency));
        }

        /// <summary>A slot to call IGDB with, released on Dispose; null if none frees up within SlotWait.</summary>
        public async Task<IDisposable?> TryEnterAsync(CancellationToken ct)
        {
            return await _slots.WaitAsync(_options.SlotWait, ct) ? new Slot(_slots) : null;
        }

        /// <summary>Whether today's cap still allows an import (without counting one).</summary>
        public bool HasDailyImportLeft()
        {
            lock (_dayLock)
            {
                RollOverDay();
                return _importsToday < _options.ImportsPerDay;
            }
        }

        /// <summary>Counts one import against today's cap; false once the cap is reached.</summary>
        public bool TryTakeDailyImport()
        {
            lock (_dayLock)
            {
                RollOverDay();
                if (_importsToday >= _options.ImportsPerDay)
                    return false;
                _importsToday++;
                return true;
            }
        }

        private void RollOverDay()
        {
            var today = DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime);
            if (today != _day)
            {
                _day = today;
                _importsToday = 0;
            }
        }

        private sealed class Slot : IDisposable
        {
            private SemaphoreSlim? _slots;
            public Slot(SemaphoreSlim slots) => _slots = slots;
            public void Dispose() => Interlocked.Exchange(ref _slots, null)?.Release();
        }
    }
}
