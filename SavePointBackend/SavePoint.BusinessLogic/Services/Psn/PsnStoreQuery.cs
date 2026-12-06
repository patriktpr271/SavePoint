using SavePoint.Common.Helpers;
namespace SavePoint.BusinessLogic.Services.Psn
{
    /// <summary>One IGDB external_games row from the PlayStation Store source.</summary>
    public sealed record PsnStoreRow(long? GameId, string? Uid);

    /// <summary>Paging and query-building for IGDB's PlayStation Store external games.</summary>
    public static class PsnStoreQuery
    {
        public const int PageSize = 500;
        // A safety cap so a bad query can't loop forever: 100 pages of 500 rows per request condition.
        public const int MaxPages = 100;

        /// <summary>
        /// Fetches pages (offset 0, 500, ...) until one comes back short, or the page cap is hit.
        /// Returns the title ids per IGDB game id, how many rows were read, and whether the cap cut it short.
        /// </summary>
        public static async Task<(Dictionary<long, IReadOnlyCollection<string>> TitleIds, int Rows, bool CapHit)> FetchAllAsync(
            Func<int, Task<IReadOnlyList<PsnStoreRow>>> fetchPage, int pageSize = PageSize, int maxPages = MaxPages)
        {
            var grouped = new Dictionary<long, HashSet<string>>();
            var rows = 0;
            var capHit = false;
            for (var page = 0; ; page++)
            {
                if (page >= maxPages) { capHit = true; break; }
                var batch = await fetchPage(page * pageSize);
                rows += batch.Count; // raw count: rows without a game still make a page "full"
                foreach (var row in batch)
                {
                    if (row.GameId is not long gameId || PsnNames.TitleIdFromStoreId(row.Uid) is not string titleId) continue;
                    if (!grouped.TryGetValue(gameId, out var set))
                        grouped[gameId] = set = new HashSet<string>();
                    set.Add(titleId);
                }
                if (batch.Count < pageSize) break;
            }
            return (grouped.ToDictionary(kv => kv.Key, kv => (IReadOnlyCollection<string>)kv.Value), rows, capHit);
        }

        /// <summary>
        /// IGDB where-condition matching store uids that contain any of the given title ids, or null if none is a
        /// well-formed title id. Anything else is dropped so no quotes or wildcards reach IGDB.
        /// </summary>
        public static string? UidCondition(IEnumerable<string> titleIds)
        {
            var valid = titleIds.Where(PsnNames.IsTitleId).Distinct().ToList();
            if (valid.Count == 0) return null;
            return "(" + string.Join(" | ", valid.Select(id => $"uid ~ *\"{id}\"*")) + ")";
        }
    }
}
