using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SavePoint.Entities.Games
{
	public class Platform : Common.ApiEntity
	{
		public string Name { get; set; } = string.Empty;
		public string? Abbreviation { get; set; } = string.Empty;

		// Navigation properties
		public ICollection<GamePlatform> GamePlatforms { get; set; } = new List<GamePlatform>();
	}
}
