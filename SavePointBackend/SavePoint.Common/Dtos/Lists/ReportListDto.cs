using System.ComponentModel.DataAnnotations;

namespace SavePoint.Common.Dtos.Lists
{
	public class ReportListDto
	{
		/// <summary>One of Offensive, Spam, Other.</summary>
		[Required]
		[StringLength(30)]
		public string Reason { get; set; } = string.Empty;

		[StringLength(300)]
		public string? Note { get; set; }
	}
}
