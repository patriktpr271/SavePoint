using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using SavePoint.BusinessLogic.Services.Interfaces;

namespace SavePoint.Host.Services.Moderation
{
	public class ModerationOptions
	{
		/// <summary>OpenAI API key for the (free) moderation endpoint. Empty: only the built-in word list runs. Secret.</summary>
		public string OpenAiApiKey { get; set; } = string.Empty;
	}

	/// <summary>
	/// OpenAI's moderation endpoint (omni-moderation-latest; free, multilingual). Only the categories in
	/// <see cref="BlockedCategories"/> reject a text: violence and illicit are left out on purpose, because
	/// game lists are full of them ("Best shooters", "Hitman games").
	/// </summary>
	public class OpenAiModerationClient : IModerationApiClient
	{
		public const string Endpoint = "https://api.openai.com/v1/moderations";
		public const string Model = "omni-moderation-latest";

		public static readonly IReadOnlySet<string> BlockedCategories = new HashSet<string>
		{
			"harassment", "harassment/threatening", "hate", "hate/threatening",
			"sexual", "sexual/minors", "self-harm/intent", "self-harm/instructions",
		};

		private readonly HttpClient _http;
		private readonly ModerationOptions _options;
		private readonly ILogger<OpenAiModerationClient> _logger;

		public OpenAiModerationClient(HttpClient http, ModerationOptions options, ILogger<OpenAiModerationClient> logger)
		{
			_http = http;
			_options = options;
			_logger = logger;
		}

		public bool Enabled => !string.IsNullOrWhiteSpace(_options.OpenAiApiKey);

		public async Task<IReadOnlyList<string>?> CheckAsync(string text, CancellationToken ct = default)
		{
			if (!Enabled)
				return Array.Empty<string>();

			try
			{
				using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint)
				{
					Content = JsonContent.Create(new { model = Model, input = text }),
				};
				request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.OpenAiApiKey);

				using var response = await _http.SendAsync(request, ct);
				if (!response.IsSuccessStatusCode)
				{
					// Never log the text or the key; the status is enough to tell a bad key (401) from rate limiting (429).
					_logger.LogWarning("Moderation API answered {Status}", (int)response.StatusCode);
					return null;
				}

				using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
				return ParseBlockedCategories(doc.RootElement);
			}
			catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException or KeyNotFoundException or IndexOutOfRangeException)
			{
				_logger.LogWarning("Moderation API call failed: {Error}", ex.GetType().Name);
				return null;
			}
		}

		/// <summary>The blocked categories flagged in a moderation response; throws if the shape is unexpected.</summary>
		public static IReadOnlyList<string> ParseBlockedCategories(JsonElement root)
		{
			var result = root.GetProperty("results")[0];
			var hits = new List<string>();
			foreach (var category in result.GetProperty("categories").EnumerateObject())
			{
				if (category.Value.ValueKind == JsonValueKind.True && BlockedCategories.Contains(category.Name))
					hits.Add(category.Name);
			}
			return hits;
		}
	}
}
