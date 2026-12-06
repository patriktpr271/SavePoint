using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using SavePoint.BusinessLogic.Mappings;
using SavePoint.BusinessLogic.Services.Interfaces;
using SavePoint.BusinessLogic.Services.Psn;
using SavePoint.Common.Dtos.Psn;
using SavePoint.Common.Helpers;
using SavePoint.DAL.Repositories.Interfaces;
using SavePoint.Entities.Psn;
using Hangfire;

namespace SavePoint.BusinessLogic.Services
{
    public class PsnLibraryService : IPsnLibraryService
    {
        private const int MaxOnlineIdLength = 16;
        private static readonly TimeSpan ImportCooldown = TimeSpan.FromMinutes(10);
        private static readonly TimeSpan TrophyCacheTime = TimeSpan.FromMinutes(10);
        private static readonly string[] PlatformOrder = { "PS5", "PS4", "PS3", "PSVITA" };
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        private readonly IPsnClient _client;
        private readonly IPsnLibraryRepository _library;
        private readonly IGameRepository _games;
        private readonly IIGDBImportService _igdb;
        /// <summary>Most unmatched rows one missing-games job looks up.</summary>
        public const int MaxMissingPerJob = 2000;

        private readonly IBackgroundJobClient _jobs;
        private readonly IMemoryCache _cache;
        private readonly ILogger<PsnLibraryService> _logger;

        public PsnLibraryService(IPsnClient client, IPsnLibraryRepository library, IGameRepository games,
            IIGDBImportService igdb, IBackgroundJobClient jobs, IMemoryCache cache, ILogger<PsnLibraryService> logger)
        {
            _client = client;
            _library = library;
            _games = games;
            _igdb = igdb;
            _jobs = jobs;
            _cache = cache;
            _logger = logger;
        }

        public async Task<PsnStatusDto> GetStatusAsync(string userId)
        {
            var link = await _library.GetStatusAsync(userId);
            if (link == null)
                return new PsnStatusDto { ImportAvailable = _client.Available };

            var cards = await LoadCardsAsync(userId);
            return new PsnStatusDto
            {
                Linked = true,
                OnlineId = link.OnlineId,
                AvatarUrl = link.AvatarUrl,
                Trophies = ParseSummary(link.TrophySummaryJson),
                TrophiesVisible = link.TrophiesVisible,
                HistoryVisible = link.HistoryVisible,
                LastImportAt = link.LastImportAt,
                ImportAvailable = _client.Available,
                Games = cards.Count,
                InCatalogue = cards.Count(c => c.GameId != null),
            };
        }

        public async Task<PsnLinkOutcome> LinkAsync(string userId, string onlineId)
        {
            var name = (onlineId ?? string.Empty).Trim();
            if (name.Length == 0 || name.Length > MaxOnlineIdLength)
                return PsnLinkOutcome.NotFound;

            var profile = await _client.FindProfileAsync(name);
            if (profile.Status == PsnStatus.NotFound) return PsnLinkOutcome.NotFound;
            if (profile.Status == PsnStatus.Private) return PsnLinkOutcome.Private;
            if (profile.Status != PsnStatus.Ok || profile.Value == null) return PsnLinkOutcome.Unavailable;
            var found = profile.Value;

            var trophyTitles = await _client.GetTrophyTitlesAsync(found.AccountId);
            var played = await _client.GetPlayedTitlesAsync(found.AccountId);
            if (IsFailure(trophyTitles.Status) || IsFailure(played.Status))
                return PsnLinkOutcome.Unavailable;

            var trophiesVisible = trophyTitles.Status == PsnStatus.Ok;
            var historyVisible = played.Status == PsnStatus.Ok;
            if (!trophiesVisible && !historyVisible)
                return PsnLinkOutcome.Private;

            string? summaryJson = null;
            if (trophiesVisible)
            {
                var summary = await _client.GetTrophySummaryAsync(found.AccountId);
                if (IsFailure(summary.Status)) return PsnLinkOutcome.Unavailable;
                if (summary.Status == PsnStatus.Ok && summary.Value != null)
                    summaryJson = JsonSerializer.Serialize(summary.Value, Json);
            }

            // Linking a different account (or linking after none): no earlier rows may show up under the new one.
            // Link first, as in UnlinkAsync: an import of the old account still running then fails its account check.
            var previous = await _library.GetLinkAsync(userId);
            await _library.SetLinkAsync(userId, new PsnUserLink(found.AccountId, found.OnlineId, found.AvatarUrl, null,
                trophiesVisible, historyVisible, summaryJson));
            if (previous.AccountId != found.AccountId)
                await _library.DeleteForUserAsync(userId);
            _jobs.Enqueue<IPsnLibraryService>(s => s.ImportAsync(userId));
            MarkImportRequested(userId);
            return PsnLinkOutcome.Linked;
        }

        public async Task UnlinkAsync(string userId)
        {
            // Link first: a running import then fails its account re-check and writes nothing.
            await _library.ClearLinkAsync(userId);
            await _library.DeleteForUserAsync(userId);
        }

        public async Task<bool> RequestImportAsync(string userId)
        {
            var link = await _library.GetLinkAsync(userId);
            if (link.AccountId == null || IsCoolingDown(link.LastImportAt) || _cache.TryGetValue(RequestKey(userId), out _))
                return false;
            _jobs.Enqueue<IPsnLibraryService>(s => s.ImportAsync(userId));
            MarkImportRequested(userId);
            return true;
        }

        public async Task ImportAsync(string userId)
        {
            if (!_client.Available)
                return;
            var link = await _library.GetLinkAsync(userId);
            if (link.AccountId == null)
                return;
            var accountId = link.AccountId;

            var summary = await _client.GetTrophySummaryAsync(accountId);
            var trophyTitles = await _client.GetTrophyTitlesAsync(accountId);
            var played = await _client.GetPlayedTitlesAsync(accountId);
            // Sony not answering: fail so Hangfire retries, and leave the stored library alone.
            if (IsFailure(summary.Status) || IsFailure(trophyTitles.Status) || IsFailure(played.Status))
                throw new InvalidOperationException(
                    $"PSN did not answer for the import (summary {summary.Status}, trophies {trophyTitles.Status}, played {played.Status}).");

            var trophiesVisible = trophyTitles.Status == PsnStatus.Ok;
            var historyVisible = played.Status == PsnStatus.Ok;
            var titles = trophiesVisible ? trophyTitles.Value : null;
            var playedTitles = historyVisible ? played.Value : null;

            IReadOnlyDictionary<string, string> listIds = new Dictionary<string, string>();
            if (titles != null && playedTitles is { Count: > 0 })
            {
                var ids = await _client.GetTrophyListIdsAsync(accountId, playedTitles.Select(p => p.TitleId).Distinct().ToList());
                if (IsFailure(ids.Status))
                    throw new InvalidOperationException($"PSN did not answer for the import (trophy list ids {ids.Status}).");
                listIds = ids.Value ?? listIds;
            }

            var rows = PsnLibraryMerger.Merge(userId, titles, playedTitles, listIds);
            await MatchAsync(rows);

            string? summaryJson = summary.Status == PsnStatus.Ok && summary.Value != null && trophiesVisible
                ? JsonSerializer.Serialize(summary.Value, Json)
                : null;

            // Unlinked or relinked meanwhile: the repository checks the account inside its transaction and writes nothing.
            if (!await _library.ReplaceForUserAsync(userId, accountId, rows))
                return;
            await _library.SetImportResultAsync(userId, accountId, DateTime.UtcNow, trophiesVisible, historyVisible, summaryJson);
            _logger.LogInformation("PlayStation import for {UserId}: {Rows} rows, {Matched} matched to the catalogue",
                userId, rows.Count, rows.Count(r => r.GameId != null));

            // The rest may be on IGDB outside the catalogue: fetch those in the background.
            if (rows.Any(r => r.GameId == null))
                _jobs.Enqueue<IPsnLibraryService>(s => s.ImportMissingGamesAsync(userId));
        }

        public async Task ImportMissingGamesAsync(string userId)
        {
            // Unlinked since the import queued this: nothing to add to.
            if ((await _library.GetLinkAsync(userId)).AccountId == null)
                return;
            var rows = (await _library.GetForUserAsync(userId)).Where(r => r.GameId == null).Take(MaxMissingPerJob).ToList();
            if (rows.Count == 0)
                return;

            var titleIds = rows.SelectMany(r => r.Titles).Select(t => PsnNames.TitleIdFromStoreId(t.TitleId))
                .OfType<string>().Distinct().ToList();
            var byTitleId = titleIds.Count == 0 ? 0 : await _igdb.ImportGamesByPsnTitleIdsAsync(titleIds);
            var found = await MatchFromCatalogueAsync(rows);

            // IGDB has no store row for many titles (PS5 ones especially): try an exact name among PlayStation games.
            var names = rows.Where(r => !found.ContainsKey(r.Id)).Select(r => r.Name).ToList();
            var byName = names.Count == 0 ? 0 : await _igdb.ImportPsnGamesByNamesAsync(names);
            if (names.Count > 0)
            {
                foreach (var (rowId, gameId) in await MatchFromCatalogueAsync(rows.Where(r => !found.ContainsKey(r.Id)).ToList()))
                    found[rowId] = gameId;
            }

            var updated = found.Count == 0 ? 0 : await _library.SetGameIdsAsync(userId, found);
            _logger.LogInformation(
                "PlayStation games job for {UserId}: {Rows} unmatched rows, {ByTitleId} games added by title id, {ByName} by name, {Updated} rows matched",
                userId, rows.Count, byTitleId, byName, updated);
        }

        /// <summary>Row id → catalogue game id, by stored title id first, then by unique PlayStation game name.</summary>
        private async Task<Dictionary<Guid, Guid>> MatchFromCatalogueAsync(List<PsnLibraryGame> rows)
        {
            var result = new Dictionary<Guid, Guid>();
            var titleIds = rows.SelectMany(r => r.Titles).Select(t => PsnNames.TitleIdFromStoreId(t.TitleId))
                .OfType<string>().Distinct().ToList();
            var byTitle = titleIds.Count == 0 ? new Dictionary<string, Guid>() : await _games.GetIdsByPsnTitleIdsAsync(titleIds);
            foreach (var row in rows)
            {
                foreach (var title in row.Titles)
                {
                    if (PsnNames.TitleIdFromStoreId(title.TitleId) is { } baseId && byTitle.TryGetValue(baseId, out var id))
                    {
                        result[row.Id] = id;
                        break;
                    }
                }
            }

            var names = rows.Where(r => !result.ContainsKey(r.Id)).Select(r => PsnNames.Normalise(r.Name))
                .Where(n => n.Length > 0).Distinct().ToList();
            if (names.Count == 0)
                return result;
            var byName = await _games.GetPlayStationIdsByNormalisedNameAsync(names);
            foreach (var row in rows.Where(r => !result.ContainsKey(r.Id)))
            {
                if (byName.TryGetValue(PsnNames.Normalise(row.Name), out var id))
                    result[row.Id] = id;
            }
            return result;
        }

        public async Task<List<PsnLibraryCardDto>> GetLibraryAsync(string userId)
        {
            if ((await _library.GetLinkAsync(userId)).AccountId == null)
                return new List<PsnLibraryCardDto>();
            return await LoadCardsAsync(userId);
        }

        private async Task<List<PsnLibraryCardDto>> LoadCardsAsync(string userId)
        {
            var rows = await _library.GetForUserAsync(userId);
            return PsnLibraryCards.Group(rows, g => g.ToCardDto());
        }

        public async Task<PsnGameTrophiesDto> GetGameTrophiesAsync(string userId, Guid gameId, CancellationToken ct = default)
        {
            var link = await _library.GetLinkAsync(userId);
            if (link.AccountId == null)
                return new PsnGameTrophiesDto();
            var rows = await _library.GetRowsForGameAsync(userId, gameId);
            if (rows.Count == 0)
                return new PsnGameTrophiesDto();

            var lists = new List<PsnTrophyListDto>();
            foreach (var row in rows
                .Where(r => r.NpCommunicationId != null)
                .OrderBy(r => { var i = Array.IndexOf(PlatformOrder, r.Platform); return i < 0 ? int.MaxValue : i; }))
            {
                var key = $"psn:{userId}:{link.AccountId}:{row.NpCommunicationId}";
                if (!_cache.TryGetValue(key, out IReadOnlyList<PsnTrophy>? trophies) || trophies == null)
                {
                    var result = await _client.GetTitleTrophiesAsync(link.AccountId, row.NpCommunicationId!, row.NpServiceName ?? "trophy", ct);
                    if (result.Status != PsnStatus.Ok || result.Value == null)
                    {
                        lists.Add(new PsnTrophyListDto { Platform = row.Platform, Progress = row.TrophyProgress, Unavailable = true });
                        continue;
                    }
                    trophies = Arrange(result.Value);
                    _cache.Set(key, trophies, TrophyCacheTime);
                }
                lists.Add(new PsnTrophyListDto { Platform = row.Platform, Progress = row.TrophyProgress, Trophies = trophies });
            }

            return new PsnGameTrophiesDto { InLibrary = true, Lists = lists };
        }

        // ---- helpers ----

        private static string RequestKey(string userId) => $"psn:import-requested:{userId}";

        private void MarkImportRequested(string userId) => _cache.Set(RequestKey(userId), true, ImportCooldown);

        private static bool IsFailure(PsnStatus status) => status is PsnStatus.Unavailable or PsnStatus.RateLimited;

        private static bool IsCoolingDown(DateTime? lastImportAt) =>
            lastImportAt.HasValue && DateTime.UtcNow - lastImportAt.Value < ImportCooldown;

        private static PsnTrophySummary? ParseSummary(string? json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            try { return JsonSerializer.Deserialize<PsnTrophySummary>(json, Json); }
            catch (JsonException) { return null; }
        }

        /// <summary>Earned first (newest first), then unearned by how many players have them (most first); secrets masked until earned.</summary>
        private static List<PsnTrophy> Arrange(IReadOnlyList<PsnTrophy> trophies)
        {
            var earned = trophies.Where(t => t.Earned).OrderByDescending(t => t.EarnedAt);
            var unearned = trophies.Where(t => !t.Earned)
                .OrderByDescending(t => t.EarnedRate.HasValue)
                .ThenByDescending(t => t.EarnedRate)
                .Select(t => t.Hidden ? t with { Name = "Hidden trophy", Description = null, IconUrl = null } : t);
            return earned.Concat(unearned).ToList();
        }

        /// <summary>
        /// Sets GameId on each row: by title id (asking IGDB for unknown ones), then by normalised name.
        /// Sony sends ids like PPSA01234_00; the catalogue stores the base id (PPSA01234), so lookups use that.
        /// </summary>
        private async Task MatchAsync(List<PsnLibraryGame> rows)
        {
            var titleIds = rows.SelectMany(r => r.Titles).Select(t => PsnNames.TitleIdFromStoreId(t.TitleId))
                .OfType<string>().Distinct().ToList();
            var byTitle = titleIds.Count == 0 ? new Dictionary<string, Guid>() : await _games.GetIdsByPsnTitleIdsAsync(titleIds);

            var unknown = titleIds.Where(id => !byTitle.ContainsKey(id)).ToList();
            if (unknown.Count > 0)
            {
                try
                {
                    if (await _igdb.LinkPsnTitleIdsAsync(unknown) > 0)
                    {
                        foreach (var (titleId, gameId) in await _games.GetIdsByPsnTitleIdsAsync(unknown))
                            byTitle[titleId] = gameId;
                    }
                }
                catch (Exception ex)
                {
                    // IGDB down or rate limited: match what we can.
                    _logger.LogWarning(ex, "Looking up {Count} PSN title ids on IGDB failed", unknown.Count);
                }
            }

            foreach (var row in rows)
            {
                foreach (var title in row.Titles)
                {
                    if (PsnNames.TitleIdFromStoreId(title.TitleId) is { } baseId && byTitle.TryGetValue(baseId, out var id))
                    {
                        row.GameId = id;
                        break;
                    }
                }
            }

            var unmatched = rows.Where(r => r.GameId == null).ToList();
            if (unmatched.Count == 0) return;
            var byName = await _games.GetPlayStationIdsByNormalisedNameAsync(
                unmatched.Select(r => PsnNames.Normalise(r.Name)).Where(n => n.Length > 0).Distinct().ToList());
            foreach (var row in unmatched)
            {
                if (byName.TryGetValue(PsnNames.Normalise(row.Name), out var id))
                    row.GameId = id;
            }
        }
    }
}
