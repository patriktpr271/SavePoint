using SavePoint.Common.Dtos.Psn;
using SavePoint.Entities.Psn;

namespace SavePoint.BusinessLogic.Services.Psn
{
    /// <summary>Combines a user's PSN trophy lists and played titles into library rows.</summary>
    public static class PsnLibraryMerger
    {
        // Column sizes of PsnLibraryGame / PsnLibraryTitle; Sony values that do not fit are not stored.
        private const int MaxNpCommunicationIdLength = 32;
        private const int MaxTitleIdLength = 12;
        private static readonly HashSet<string> KnownPlatforms = new(StringComparer.Ordinal) { "PS5", "PS4", "PS3", "PSVITA", "PSPC" };
        private static readonly HashSet<string> KnownServiceNames = new(StringComparer.Ordinal) { "trophy", "trophy2" };

        /// <summary>A known platform, or empty for anything else Sony sends.</summary>
        private static string ClampPlatform(string? platform) =>
            platform != null && KnownPlatforms.Contains(platform) ? platform : string.Empty;

        /// <summary>
        /// One row per distinct trophy list; each played title joins the row of its trophy list, or becomes its own row
        /// when it has none. A null list means that half of the profile is private. Duplicates collapse, first one wins.
        /// GameId is left null; matching to the catalogue happens afterwards.
        /// </summary>
        public static List<PsnLibraryGame> Merge(
            string userId,
            IReadOnlyList<PsnTrophyTitle>? trophyTitles,
            IReadOnlyList<PsnPlayedTitle>? played,
            IReadOnlyDictionary<string, string> trophyListByTitleId)
        {
            var rows = new List<PsnLibraryGame>();
            var byList = new Dictionary<string, PsnLibraryGame>(StringComparer.Ordinal);

            foreach (var t in trophyTitles ?? Array.Empty<PsnTrophyTitle>())
            {
                // Oversized ids or an unknown trophy service: skip the list (its trophies could not be fetched anyway).
                if (string.IsNullOrEmpty(t.NpCommunicationId) || t.NpCommunicationId.Length > MaxNpCommunicationIdLength
                    || !KnownServiceNames.Contains(t.NpServiceName))
                    continue;
                if (byList.ContainsKey(t.NpCommunicationId)) continue;
                var row = new PsnLibraryGame
                {
                    UserId = userId,
                    NpCommunicationId = t.NpCommunicationId,
                    NpServiceName = t.NpServiceName,
                    Name = t.Name,
                    IconUrl = t.IconUrl,
                    Platform = ClampPlatform(t.Platform),
                    TrophyProgress = t.Progress,
                    EarnedPlatinum = t.Earned.Platinum,
                    EarnedGold = t.Earned.Gold,
                    EarnedSilver = t.Earned.Silver,
                    EarnedBronze = t.Earned.Bronze,
                    DefinedPlatinum = t.Defined.Platinum,
                    DefinedGold = t.Defined.Gold,
                    DefinedSilver = t.Defined.Silver,
                    DefinedBronze = t.Defined.Bronze,
                    TrophiesUpdatedAt = t.LastUpdatedAt,
                };
                byList[t.NpCommunicationId] = row;
                rows.Add(row);
            }

            var seenTitles = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in played ?? Array.Empty<PsnPlayedTitle>())
            {
                if (string.IsNullOrEmpty(p.TitleId) || p.TitleId.Length > MaxTitleIdLength) continue;
                if (!seenTitles.Add(p.TitleId)) continue;
                var title = new PsnLibraryTitle
                {
                    UserId = userId,
                    TitleId = p.TitleId,
                    PlaytimeMinutes = p.PlaytimeMinutes,
                    LastPlayedAt = p.LastPlayedAt,
                };

                if (trophyListByTitleId.TryGetValue(p.TitleId, out var listId) && byList.TryGetValue(listId, out var row))
                {
                    row.Titles.Add(title);
                    continue;
                }

                var own = new PsnLibraryGame
                {
                    UserId = userId,
                    Name = p.Name,
                    IconUrl = p.ImageUrl,
                    Platform = ClampPlatform(p.Platform),
                };
                own.Titles.Add(title);
                rows.Add(own);
            }

            return rows;
        }
    }
}
