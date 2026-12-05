using System.Globalization;
using System.Net;
using System.Text.Json;
using SavePoint.BusinessLogic.Services.Interfaces;
using SavePoint.Common.Dtos.Steam;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.WebUtilities;

namespace SavePoint.Host.Services.Steam
{
    public class SteamOptions
    {
        /// <summary>Steam Web API key (https://steamcommunity.com/dev/apikey). Only needed for library import.</summary>
        public string ApiKey { get; set; } = string.Empty;

        public bool ImportAvailable => !string.IsNullOrWhiteSpace(ApiKey);
    }

    /// <summary>Thrown when Steam doesn't give a usable answer; the message is safe to show to the user.</summary>
    public class SteamUnavailableException : Exception
    {
        public SteamUnavailableException(string message, Exception? inner = null) : base(message, inner) { }
    }

    /// <summary>
    /// The two Steam calls SavePoint makes: "Sign in through Steam" (OpenID 2.0) and reading a library
    /// (IPlayerService/GetOwnedGames).
    /// </summary>
    public partial class SteamClient : ISteamStoreClient
    {
        public const string OpenIdEndpoint = "https://steamcommunity.com/openid/login";
        private const string OpenIdNs = "http://specs.openid.net/auth/2.0";
        private const string IdentifierSelect = "http://specs.openid.net/auth/2.0/identifier_select";

        private readonly HttpClient _http;
        private readonly SteamOptions _options;

        public SteamClient(HttpClient http, SteamOptions options)
        {
            _http = http;
            _options = options;
        }

        [GeneratedRegex(@"^https://steamcommunity\.com/openid/id/(\d{17})$")]
        private static partial Regex ClaimedIdPattern();

        [GeneratedRegex("<[^>]+>")]
        private static partial Regex HtmlTag();

        private static readonly string[] ReleaseDateFormats = { "MMM d, yyyy", "d MMM, yyyy", "MMMM d, yyyy", "d MMMM, yyyy", "MMM yyyy", "MMMM yyyy" };

        /// <summary>Store details for one app; see <see cref="ISteamStoreClient"/>.</summary>
        public async Task<SteamAppDetails?> GetAppDetailsAsync(int appId, CancellationToken ct = default)
        {
            var url = $"https://store.steampowered.com/api/appdetails?appids={appId}&l=english&cc=us";
            JsonElement data;
            try
            {
                using var response = await _http.GetAsync(url, ct);
                if (response.StatusCode == HttpStatusCode.TooManyRequests || response.StatusCode == HttpStatusCode.Forbidden)
                    throw new SteamRateLimitedException();
                if (!response.IsSuccessStatusCode)
                    return null;

                await using var stream = await response.Content.ReadAsStreamAsync(ct);
                using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
                // {"<appid>": {"success": true, "data": {...}}}; success is false for removed apps.
                if (!doc.RootElement.TryGetProperty(appId.ToString(CultureInfo.InvariantCulture), out var entry)
                    || !entry.TryGetProperty("success", out var ok) || ok.ValueKind != JsonValueKind.True
                    || !entry.TryGetProperty("data", out var d) || d.ValueKind != JsonValueKind.Object)
                    return null;
                data = d.Clone();
            }
            catch (JsonException)
            {
                return null;
            }

            var details = new SteamAppDetails
            {
                AppId = appId,
                Type = Str(data, "type") ?? string.Empty,
                Name = (Str(data, "name") ?? string.Empty).Trim(),
                ShortDescription = PlainText(Str(data, "short_description")),
                Developers = StrArray(data, "developers"),
                Publishers = StrArray(data, "publishers"),
                Genres = data.TryGetProperty("genres", out var genres) && genres.ValueKind == JsonValueKind.Array
                    ? genres.EnumerateArray().Select(g => Str(g, "description")).OfType<string>().ToList()
                    : new List<string>(),
            };

            if (data.TryGetProperty("platforms", out var platforms) && platforms.ValueKind == JsonValueKind.Object)
            {
                details.Windows = platforms.TryGetProperty("windows", out var w) && w.ValueKind == JsonValueKind.True;
                details.Mac = platforms.TryGetProperty("mac", out var m) && m.ValueKind == JsonValueKind.True;
                details.Linux = platforms.TryGetProperty("linux", out var l) && l.ValueKind == JsonValueKind.True;
            }

            if (data.TryGetProperty("release_date", out var release) && release.ValueKind == JsonValueKind.Object
                && Str(release, "date") is string date
                && DateTime.TryParseExact(date.Trim(), ReleaseDateFormats, CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var parsed))
            {
                details.ReleaseDate = DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
            }

            // The portrait library image matches the IGDB covers; not every app has one.
            var portrait = $"https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/{appId}/library_600x900.jpg";
            details.CoverUrl = await ExistsAsync(portrait, ct) ? portrait : Str(data, "header_image");
            return details;
        }

        private async Task<bool> ExistsAsync(string url, CancellationToken ct)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Head, url);
                using var response = await _http.SendAsync(request, ct);
                return response.IsSuccessStatusCode;
            }
            catch (HttpRequestException)
            {
                return false;
            }
        }

        private static string? Str(JsonElement e, string name) =>
            e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        private static List<string> StrArray(JsonElement e, string name) =>
            e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
                ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!.Trim())
                    .Where(x => x.Length > 0).ToList()
                : new List<string>();

        private static string? PlainText(string? html)
        {
            if (string.IsNullOrWhiteSpace(html))
                return null;
            var text = WebUtility.HtmlDecode(HtmlTag().Replace(html, " "));
            return Regex.Replace(text, @"\s+", " ").Trim();
        }

        /// <summary>Where to send the browser to sign in on Steam. Steam sends it back to <paramref name="returnTo"/>.</summary>
        public static string BuildLoginUrl(string returnTo, string realm) =>
            QueryHelpers.AddQueryString(OpenIdEndpoint, new Dictionary<string, string?>
            {
                ["openid.ns"] = OpenIdNs,
                ["openid.mode"] = "checkid_setup",
                ["openid.return_to"] = returnTo,
                ["openid.realm"] = realm,
                ["openid.identity"] = IdentifierSelect,
                ["openid.claimed_id"] = IdentifierSelect,
            });

        /// <summary>
        /// Checks Steam's answer (the openid.* query values it sent the browser back with) by asking Steam
        /// whether it really signed it, and returns the SteamID64, or null if it isn't valid.
        /// <paramref name="expectedReturnTo"/> must be the exact address this answer arrived at.
        /// </summary>
        public async Task<string?> VerifyAsync(IReadOnlyDictionary<string, string> openIdParams, string expectedReturnTo, CancellationToken ct = default)
        {
            string? Get(string key) => openIdParams.TryGetValue(key, out var v) ? v : null;

            if (Get("openid.mode") != "id_res"
                || Get("openid.ns") != OpenIdNs
                || Get("openid.op_endpoint") != OpenIdEndpoint
                || Get("openid.return_to") != expectedReturnTo)
                return null;

            var claimedId = Get("openid.claimed_id");
            if (claimedId == null || Get("openid.identity") != claimedId)
                return null;
            var match = ClaimedIdPattern().Match(claimedId);
            if (!match.Success)
                return null;

            // Ask Steam to confirm the signature: send back exactly what it signed, with mode changed.
            var form = openIdParams
                .Where(kv => kv.Key.StartsWith("openid.", StringComparison.Ordinal))
                .ToDictionary(kv => kv.Key, kv => kv.Value);
            form["openid.mode"] = "check_authentication";

            try
            {
                using var response = await _http.PostAsync(OpenIdEndpoint, new FormUrlEncodedContent(form), ct);
                if (!response.IsSuccessStatusCode)
                    throw new SteamUnavailableException("Steam didn't answer. Try again in a moment.");
                var body = await response.Content.ReadAsStringAsync(ct);
                var valid = body.Split('\n').Any(line => line.Trim() == "is_valid:true");
                return valid ? match.Groups[1].Value : null;
            }
            catch (HttpRequestException ex)
            {
                throw new SteamUnavailableException("Couldn't reach Steam. Try again in a moment.", ex);
            }
            catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
            {
                throw new SteamUnavailableException("Steam took too long to answer. Try again in a moment.", ex);
            }
        }

        /// <summary>
        /// The games on a Steam account (free games that have been played included), with playtime.
        /// Returns null when Steam hides them: the profile's "Game details" isn't public.
        /// </summary>
        public async Task<IReadOnlyList<SteamOwnedGame>?> GetOwnedGamesAsync(string steamId, CancellationToken ct = default)
        {
            if (!_options.ImportAvailable)
                throw new SteamUnavailableException("Steam library import isn't set up on this server.");

            var url = QueryHelpers.AddQueryString("https://api.steampowered.com/IPlayerService/GetOwnedGames/v1/", new Dictionary<string, string?>
            {
                ["key"] = _options.ApiKey,
                ["steamid"] = steamId,
                ["include_played_free_games"] = "1",
                ["format"] = "json",
            });

            try
            {
                using var response = await _http.GetAsync(url, ct);
                if (!response.IsSuccessStatusCode)
                    throw new SteamUnavailableException("Steam didn't answer. Try again in a moment.");

                await using var stream = await response.Content.ReadAsStreamAsync(ct);
                using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);

                // A private library comes back as {"response":{}}.
                if (!doc.RootElement.TryGetProperty("response", out var inner)
                    || !inner.TryGetProperty("games", out var games)
                    || games.ValueKind != JsonValueKind.Array)
                {
                    return inner.ValueKind == JsonValueKind.Object && inner.TryGetProperty("game_count", out _)
                        ? Array.Empty<SteamOwnedGame>()
                        : null;
                }

                return games.EnumerateArray()
                    .Select(g => new SteamOwnedGame
                    {
                        AppId = g.TryGetProperty("appid", out var id) && id.TryGetInt32(out var appId) ? appId : 0,
                        PlaytimeMinutes = g.TryGetProperty("playtime_forever", out var p) && p.TryGetInt32(out var minutes) ? minutes : 0,
                        // 0 means never played.
                        LastPlayedAt = g.TryGetProperty("rtime_last_played", out var t) && t.TryGetInt64(out var unix) && unix > 0
                            ? DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime
                            : null,
                    })
                    .Where(g => g.AppId > 0)
                    .ToList();
            }
            catch (HttpRequestException ex)
            {
                throw new SteamUnavailableException("Couldn't reach Steam. Try again in a moment.", ex);
            }
            catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
            {
                throw new SteamUnavailableException("Steam took too long to answer. Try again in a moment.", ex);
            }
            catch (JsonException ex)
            {
                throw new SteamUnavailableException("Steam sent an answer SavePoint couldn't read. Try again later.", ex);
            }
        }
    }
}
