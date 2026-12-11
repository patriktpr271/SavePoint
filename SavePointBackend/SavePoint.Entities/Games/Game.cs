using SavePoint.Entities.Lists;
using SavePoint.Entities.Reviews;
using SavePoint.Entities.Popularity;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SavePoint.Entities.Games
{
	public class Game : Common.ApiEntity
	{
		public string Name { get; set; } = string.Empty;
		public string? Summary { get; set; } = string.Empty;
		public string? CoverUrl { get; set; } = string.Empty;
		public double Rating { get; set; }
		public DateTime ReleaseDate { get; set; }

		/// <summary>Steam app id (from IGDB's external games), for "Play on Steam" links and Steam library import.</summary>
		public int? SteamAppId { get; set; }

		/// <summary>
		/// Adult (sexual) content: IGDB theme "Erotic", an ESRB AO rating or Steam's "Adult Only Sexual Content" /
		/// "Frequent Nudity or Sexual Content" descriptors (see AdultContentRules). Hidden unless the viewer opted in.
		/// </summary>
		public bool IsAdult { get; set; }

		//navigation properties
		public ICollection<GameGenre> GameGenres { get; set; } = new List<GameGenre>();
		public ICollection<GamePlatform> GamePlatforms { get; set; } = new List<GamePlatform>();
		public ICollection<GameCompany> GameCompanies { get; set; } = new List<GameCompany>();
		public ICollection<GamePsnTitle> PsnTitles { get; set; } = new List<GamePsnTitle>();
		public ICollection<Review> Reviews { get; set; } = new List<Review>();
		public ICollection<UserListItem> UserListItems { get; set; } = new List<UserListItem>();
		public ICollection<SavePoint.Entities.Popularity.Popularity> Popularities { get; set; } = new List<SavePoint.Entities.Popularity.Popularity>();
	}
}
