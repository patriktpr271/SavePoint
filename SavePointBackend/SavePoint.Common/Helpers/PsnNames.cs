using System.Text.RegularExpressions;

namespace SavePoint.Common.Helpers
{
    /// <summary>Helpers for matching PlayStation Network titles to catalogue games.</summary>
    public static class PsnNames
    {
        private static readonly Regex TitleIdPattern = new(@"(CUSA|PPSA|NPUA|NPEA|NPUB|NPEB|PCSA|PCSE)\d{5}", RegexOptions.Compiled);
        private static readonly Regex PlatformSuffix = new(@"(\s\(ps[45]\)|\s-\sps4\s&\sps5|\sps4\s&\sps5|\sps[45])$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex NonAlphanumeric = new(@"[^\p{L}\p{N}]+", RegexOptions.Compiled);

        /// <summary>A comparison key: case, trademark signs, apostrophe style, platform suffix and punctuation ignored.</summary>
        public static string Normalise(string name)
        {
            var s = name.ToLowerInvariant()
                .Replace("™", "").Replace("®", "").Replace("©", "")
                .Replace('’', '\'');
            s = PlatformSuffix.Replace(s.TrimEnd(), "");
            return NonAlphanumeric.Replace(s, " ").Trim();
        }

        private static readonly Regex WholeTitleId = new(@"^(CUSA|PPSA|NPUA|NPEA|NPUB|NPEB|PCSA|PCSE)\d{5}\z", RegexOptions.Compiled);

        /// <summary>True if the whole string is a well-formed PSN title id.</summary>
        public static bool IsTitleId(string? value) => value != null && WholeTitleId.IsMatch(value);

        /// <summary>The base title id (e.g. CUSA00552) inside a PlayStation Store id like UP9000-CUSA00552_00-THELASTOFUS00000, or a played-title id like CUSA00552_00.</summary>
        public static string? TitleIdFromStoreId(string? storeUid)
        {
            if (string.IsNullOrEmpty(storeUid)) return null;
            var match = TitleIdPattern.Match(storeUid);
            return match.Success ? match.Value : null;
        }
    }
}
