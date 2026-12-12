using System;

namespace SavePoint.Common.Dtos.Games
{
    public class GameCardDto
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? CoverUrl { get; set; }
        public double Rating { get; set; }
        public DateTime ReleaseDate { get; set; }       
        public decimal? PopularityScore { get; set; }

        /// <summary>Steam app id, for a "Play on Steam" link (steam://rungameid/...). Null if not on Steam.</summary>
        public int? SteamAppId { get; set; }

        /// <summary>Adult (sexual) content; such games are only listed for users who turned on "Show adult games".</summary>
        public bool IsAdult { get; set; }
    }
}