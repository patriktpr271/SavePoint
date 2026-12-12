using SavePoint.Common.Dtos.Games;
using SavePoint.Common.Dtos.Psn;
using SavePoint.Entities.Games;
using SavePoint.Entities.Psn;

namespace SavePoint.BusinessLogic.Services.Psn
{
    /// <summary>Groups library rows into the cards shown to the user.</summary>
    public static class PsnLibraryCards
    {
        private static readonly string[] PlatformOrder = { "PS5", "PS4", "PS3", "PSVITA" };

        /// <summary>Rows matched to the same catalogue game become one card; unmatched rows stay one card each.</summary>
        public static List<PsnLibraryCardDto> Group(IReadOnlyList<PsnLibraryGame> rows, Func<Game, GameCardDto> toCard)
        {
            var groups = new List<List<PsnLibraryGame>>();
            var byGame = new Dictionary<Guid, List<PsnLibraryGame>>();
            foreach (var row in rows)
            {
                if (row.GameId is { } id)
                {
                    if (!byGame.TryGetValue(id, out var group))
                    {
                        group = new List<PsnLibraryGame>();
                        byGame[id] = group;
                        groups.Add(group);
                    }
                    group.Add(row);
                }
                else
                {
                    groups.Add(new List<PsnLibraryGame> { row });
                }
            }

            return groups
                .Select(g => ToCard(g, toCard))
                .OrderByDescending(c => c.LastPlayedAt.HasValue)
                .ThenByDescending(c => c.LastPlayedAt)
                .ToList();
        }

        private static PsnLibraryCardDto ToCard(List<PsnLibraryGame> group, Func<Game, GameCardDto> toCard)
        {
            var first = group[0];
            var game = group.Select(r => r.Game).FirstOrDefault(g => g != null);
            var titles = group.SelectMany(r => r.Titles).ToList();

            var playtimes = titles.Where(t => t.PlaytimeMinutes.HasValue).ToList();
            var lastPlayed = titles.Where(t => t.LastPlayedAt.HasValue).Select(t => t.LastPlayedAt).Max()
                ?? group.Where(r => r.TrophiesUpdatedAt.HasValue).Select(r => r.TrophiesUpdatedAt).Max();

            return new PsnLibraryCardDto
            {
                GameId = first.GameId,
                Game = game != null ? toCard(game) : null,
                Name = game?.Name ?? first.Name,
                IconUrl = group.Select(r => r.IconUrl).FirstOrDefault(u => !string.IsNullOrEmpty(u)),
                Platforms = group.Select(r => r.Platform).Distinct()
                    .OrderBy(p => { var i = Array.IndexOf(PlatformOrder, p); return i < 0 ? int.MaxValue : i; })
                    .ToList(),
                TrophyProgress = group.Max(r => r.TrophyProgress),
                Platinum = group.Any(r => r.EarnedPlatinum > 0),
                PlaytimeMinutes = playtimes.Count == 0 ? null : playtimes.Sum(t => t.PlaytimeMinutes!.Value),
                LastPlayedAt = lastPlayed,
            };
        }
    }
}
