using Hangfire;
using Microsoft.Extensions.Logging;
using SavePoint.BusinessLogic.Services.Interfaces;
using SavePoint.DAL.Repositories.Interfaces;

namespace SavePoint.BusinessLogic.Services.Moderation
{
	/// <summary>
	/// Hangfire job: runs the content check on lists that haven't been through it (lists from before the check,
	/// and lists saved while the moderation API was down). It only flags lists for the admin Lists page
	/// ("Flagged" tab); it never hides or changes a list.
	/// </summary>
	public class ListModerationScanService
	{
		public const string RecurringJobId = "scan-list-content";
		public const int BatchSize = 200;

		private readonly IUserListRepository _lists;
		private readonly IContentModerationService _moderation;
		private readonly ILogger<ListModerationScanService> _logger;

		/// <summary>Pause between lists, to stay well under the moderation API's rate limit.</summary>
		public TimeSpan PauseBetweenLists { get; set; } = TimeSpan.FromMilliseconds(500);

		public ListModerationScanService(IUserListRepository lists, IContentModerationService moderation, ILogger<ListModerationScanService> logger)
		{
			_lists = lists;
			_moderation = moderation;
			_logger = logger;
		}

		/// <summary>Checks up to <see cref="BatchSize"/> lists. Returns how many it flagged.</summary>
		[DisableConcurrentExecution(timeoutInSeconds: 600)]
		[AutomaticRetry(Attempts = 0)]
		public async Task<int> ScanAsync()
		{
			var lists = await _lists.GetListsAwaitingModerationAsync(BatchSize);
			var checkedCount = 0;
			var flagged = 0;

			foreach (var list in lists)
			{
				// A built-in list's name is fixed by the app, only its description is the user's.
				var name = list.IsDefault ? ModerationResult.Pass() : await _moderation.CheckAsync(list.Name);
				var description = await _moderation.CheckAsync(list.Description);

				if (!name.FullyChecked || !description.FullyChecked)
				{
					_logger.LogWarning("List content scan stopped after {Checked} lists: moderation API unavailable", checkedCount);
					break;
				}

				var reasons = new List<string>();
				if (!name.Allowed) reasons.Add($"name: {name.Reason}");
				if (!description.Allowed) reasons.Add($"description: {description.Reason}");
				var flag = reasons.Count == 0 ? null : Truncate(string.Join("; ", reasons), 200);

				await _lists.SetModerationResultAsync(list.Id, flag, DateTime.UtcNow);
				checkedCount++;
				if (flag != null)
					flagged++;

				if (PauseBetweenLists > TimeSpan.Zero)
					await Task.Delay(PauseBetweenLists);
			}

			_logger.LogInformation("List content scan: {Checked} checked, {Flagged} flagged", checkedCount, flagged);
			return flagged;
		}

		private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
	}
}
