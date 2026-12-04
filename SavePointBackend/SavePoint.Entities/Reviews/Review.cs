using SavePoint.Entities.Games;
using SavePoint.Entities.Users;

namespace SavePoint.Entities.Reviews
{
	public class Review : Common.BaseEntity
	{
		public string UserId { get; set; } = string.Empty;
		public ApplicationUser User { get; set; } = null!;

		public Guid GameId { get; set; }
		public Game Game { get; set; } = null!;
		public int Rating { get; set; } 
		public string Content { get; set; } = string.Empty;
	}
}
