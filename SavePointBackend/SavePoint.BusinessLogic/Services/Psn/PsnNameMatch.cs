using SavePoint.Common.Helpers;

namespace SavePoint.BusinessLogic.Services.Psn
{
    /// <summary>Picks the IGDB game a PSN title name stands for, from an IGDB name search.</summary>
    public static class PsnNameMatch
    {
        /// <summary>IGDB platform ids: PS3, PS Vita, PS4, PS5.</summary>
        public const string IgdbPlatformIds = "9,46,48,167";

        /// <summary>
        /// The one candidate whose name equals the wanted name once both are normalised; null when none or
        /// several do, so a similar title never gets linked by mistake.
        /// </summary>
        public static long? Pick(string wanted, IEnumerable<(long Id, string Name)> candidates)
        {
            var key = PsnNames.Normalise(wanted);
            if (key.Length == 0)
                return null;
            var matches = candidates.Where(c => PsnNames.Normalise(c.Name) == key).Select(c => c.Id).Distinct().ToList();
            return matches.Count == 1 ? matches[0] : null;
        }
    }
}
