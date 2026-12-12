using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using RestEase;
using SavePoint.BusinessLogic.Services.Interfaces;
using SavePoint.DAL.Repositories.Interfaces;

namespace SavePoint.BusinessLogic.Services.Igdb
{
    public sealed class IgdbFallbackService : IIgdbFallbackService
    {
        /// <summary>Asked from IGDB per search; some of them may already be in SavePoint.</summary>
        private const int SearchLimit = 20;

        /// <summary>Returned per search.</summary>
        private const int MaxResults = 10;

        private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled);

        private readonly IIgdbSearchClient _client;
        private readonly IGameRepository _games;
        private readonly IIGDBImportService _import;
        private readonly IgdbOnDemandGate _gate;
        private readonly IgdbSearchCache _cache;
        private readonly ILogger<IgdbFallbackService> _logger;

        public IgdbFallbackService(IIgdbSearchClient client, IGameRepository games, IIGDBImportService import,
            IgdbOnDemandGate gate, IgdbSearchCache cache, ILogger<IgdbFallbackService> logger)
        {
            _client = client;
            _games = games;
            _import = import;
            _gate = gate;
            _cache = cache;
            _logger = logger;
        }

        /// <summary>Quotes and backslashes would end or escape IGDB's quoted search term: make them spaces.</summary>
        internal static string CleanTerm(string term) =>
            Whitespace.Replace(term.Replace('"', ' ').Replace('\\', ' '), " ").Trim();

        public async Task<IgdbSearchOutcome> SearchAsync(string term, bool includeAdult, CancellationToken ct)
        {
            var cleaned = CleanTerm(term);
            var key = cleaned.ToLowerInvariant();

            if (!_cache.TryGet(key, out var hits))
            {
                using var slot = await _gate.TryEnterAsync(ct);
                if (slot == null)
                    return new IgdbSearchOutcome(IgdbFallbackStatus.Busy, Array.Empty<IgdbSearchHit>());
                try
                {
                    hits = await _client.SearchAsync(cleaned, SearchLimit, ct);
                }
                catch (Exception ex) when (IsIgdbFailure(ex, ct))
                {
                    _logger.LogWarning("IGDB search failed: {Error}", ex.Message);
                    return new IgdbSearchOutcome(IgdbFallbackStatus.Unavailable, Array.Empty<IgdbSearchHit>());
                }
                _cache.Set(key, hits);
            }

            // Checked on every request, so games imported since the search was cached drop out.
            var inSavePoint = await _games.GetExistingExternalIdsAsync(hits.Select(h => h.IgdbId));
            var games = hits
                .Where(h => !inSavePoint.Contains(h.IgdbId) && (includeAdult || !h.IsAdult))
                .Take(MaxResults)
                .ToList();
            return new IgdbSearchOutcome(IgdbFallbackStatus.Ok, games);
        }

        public async Task<IgdbImportOutcome> ImportAsync(long igdbId, CancellationToken ct)
        {
            var known = await _games.GetIdsByExternalIdsAsync(new[] { igdbId });
            if (known.TryGetValue(igdbId, out var existingId))
                return new IgdbImportOutcome(IgdbFallbackStatus.Ok, existingId);

            // Only imports that succeed count: requests for games IGDB doesn't have must not use up the cap.
            if (!_gate.HasDailyImportLeft())
                return new IgdbImportOutcome(IgdbFallbackStatus.QuotaExceeded, null);

            using var slot = await _gate.TryEnterAsync(ct);
            if (slot == null)
                return new IgdbImportOutcome(IgdbFallbackStatus.Busy, null);

            try
            {
                var id = await _import.ImportOnDemandGameAsync(igdbId);
                if (id == null)
                    return new IgdbImportOutcome(IgdbFallbackStatus.NotFound, null);
                _gate.TryTakeDailyImport();
                _logger.LogInformation("Imported IGDB game {IgdbId} on demand as {GameId}", igdbId, id);
                return new IgdbImportOutcome(IgdbFallbackStatus.Ok, id);
            }
            catch (Exception ex) when (IsIgdbFailure(ex, ct))
            {
                _logger.LogWarning("IGDB import of {IgdbId} failed: {Error}", igdbId, ex.Message);
                return new IgdbImportOutcome(IgdbFallbackStatus.Unavailable, null);
            }
        }

        /// <summary>IGDB errors and timeouts, but not the visitor cancelling the request.</summary>
        private static bool IsIgdbFailure(Exception ex, CancellationToken ct) =>
            ex is ApiException or HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested);
    }
}
