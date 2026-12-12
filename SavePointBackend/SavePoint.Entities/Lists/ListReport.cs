using SavePoint.Entities.Users;
using System.ComponentModel.DataAnnotations;

namespace SavePoint.Entities.Lists
{
	/// <summary>
	/// A user's report that a list breaks the rules. Open until an admin deletes the list
	/// (the report goes with it) or dismisses its reports (ResolvedAt is set).
	/// </summary>
	public class ListReport : Common.BaseEntity
	{
		[Required]
		public Guid UserListId { get; set; }
		public UserList UserList { get; set; } = null!;

		[Required]
		public string ReporterUserId { get; set; } = string.Empty;
		public ApplicationUser Reporter { get; set; } = null!;

		[Required]
		[StringLength(30)]
		public string Reason { get; set; } = string.Empty;

		[StringLength(300)]
		public string? Note { get; set; }

		public DateTime? ResolvedAt { get; set; }
	}

	public static class ListReportReasons
	{
		public const string Offensive = "Offensive";
		public const string Spam = "Spam";
		public const string Other = "Other";

		public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { Offensive, Spam, Other };
	}
}
