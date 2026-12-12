namespace SavePoint.BusinessLogic.Services.Interfaces
{
	/// <summary>The outcome of checking one piece of user text.</summary>
	/// <param name="Allowed">False when the text must be rejected.</param>
	/// <param name="Reason">Why it was rejected (for admins and logs, never shown to the author), e.g. "blocked word" or "hate, harassment".</param>
	/// <param name="FullyChecked">
	/// False when the moderation API was configured but couldn't be reached, so only the word list ran.
	/// The text is allowed (fail open) and the background scan checks it again later.
	/// </param>
	public sealed record ModerationResult(bool Allowed, string? Reason, bool FullyChecked)
	{
		public static ModerationResult Pass(bool fullyChecked = true) => new(true, null, fullyChecked);
		public static ModerationResult Reject(string reason) => new(false, reason, true);
	}

	/// <summary>Checks user-written text (list names and descriptions) for offensive content.</summary>
	public interface IContentModerationService
	{
		Task<ModerationResult> CheckAsync(string? text, CancellationToken ct = default);
	}

	/// <summary>An external moderation model (OpenAI's moderation endpoint in production).</summary>
	public interface IModerationApiClient
	{
		/// <summary>False when no API key is configured: only the built-in word list runs.</summary>
		bool Enabled { get; }

		/// <summary>
		/// The blocked categories the text hit (empty if it's fine), or null if the API didn't give a usable answer.
		/// </summary>
		Task<IReadOnlyList<string>?> CheckAsync(string text, CancellationToken ct = default);
	}
}
