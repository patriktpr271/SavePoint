using Microsoft.Extensions.Logging;
using SavePoint.BusinessLogic.Services.Interfaces;

namespace SavePoint.BusinessLogic.Services.Moderation
{
	/// <summary>
	/// Word list first (free, instant, catches Hungarian), then the moderation API if one is configured.
	/// If the API is configured but unreachable, the text is allowed and marked as not fully checked,
	/// so the background scan looks at it again; a moderation outage never blocks users from saving.
	/// </summary>
	public class ContentModerationService : IContentModerationService
	{
		public const string BlockedWordReason = "blocked word";

		private readonly IModerationApiClient _api;
		private readonly ILogger<ContentModerationService> _logger;

		public ContentModerationService(IModerationApiClient api, ILogger<ContentModerationService> logger)
		{
			_api = api;
			_logger = logger;
		}

		public async Task<ModerationResult> CheckAsync(string? text, CancellationToken ct = default)
		{
			if (string.IsNullOrWhiteSpace(text))
				return ModerationResult.Pass();

			if (BlockedWordFilter.ContainsBlockedWord(text))
				return ModerationResult.Reject(BlockedWordReason);

			if (!_api.Enabled)
				return ModerationResult.Pass();

			var categories = await _api.CheckAsync(text, ct);
			if (categories == null)
			{
				_logger.LogWarning("Moderation API unavailable; text allowed after word-list check only");
				return ModerationResult.Pass(fullyChecked: false);
			}

			return categories.Count == 0
				? ModerationResult.Pass()
				: ModerationResult.Reject(string.Join(", ", categories));
		}
	}
}
