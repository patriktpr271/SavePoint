using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Xml;
using Microsoft.AspNetCore.WebUtilities;
using SavePoint.BusinessLogic.Services.Interfaces;
using SavePoint.Common.Dtos.Psn;

namespace SavePoint.Host.Services.Psn
{
    public class PsnOptions
    {
        /// <summary>
        /// NPSSO cookie of SavePoint's own PSN account (https://ca.account.sony.com/api/v1/ssocookie).
        /// Secret: never log it or put it in a response. Only needed for PlayStation library import.
        /// </summary>
        public string Npsso { get; set; } = string.Empty;

        public bool ImportAvailable => !string.IsNullOrWhiteSpace(Npsso);
    }

    /// <summary>In-memory Sony tokens, shared by all PsnClient instances (the typed client itself is transient).</summary>
    public sealed class PsnTokenStore
    {
        internal SemaphoreSlim Gate { get; } = new(1, 1);
        internal string? AccessToken { get; set; }
        internal DateTime AccessExpiresAt { get; set; }
        internal string? RefreshToken { get; set; }
        internal DateTime RefreshExpiresAt { get; set; }
    }

    /// <summary>
    /// Sony's unofficial PSN endpoints (shapes taken from the psn-api package), called as SavePoint's own PSN account.
    /// Every failure becomes a PsnStatus; the NPSSO and Sony tokens are never logged or put in exceptions.
    /// </summary>
    public class PsnClient : IPsnClient
    {
        private const string AuthBase = "https://ca.account.sony.com/api/authz/v3/oauth";
        private const string TrophyBase = "https://m.np.playstation.com/api/trophy";
        private const string GamesBase = "https://m.np.playstation.com/api/gamelist/v2/users";
        private const string LegacyUserBase = "https://us-prof.np.community.playstation.net/userProfile/v1/users";
        private const string ClientId = "09515159-7237-4370-9b40-3806e67c0891";
        private const string BasicAuth = "MDk1MTUxNTktNzIzNy00MzcwLTliNDAtMzgwNmU2N2MwODkxOnVjUGprYTV0bnRCMktxc1A=";
        private const string RedirectUri = "com.scee.psxandroid.scecompcall://redirect";
        private const string Scope = "psn:mobile.v2.core psn:clientapp";
        private const string PlayedCategories = "ps4_game,ps5_native_game";
        private const int MaxTitles = 2000;
        private const int TitleIdBatch = 5;
        private static readonly TimeSpan TokenMargin = TimeSpan.FromSeconds(60);

        /// <summary>Pause between consecutive Sony calls of one listing (title-id batches, pages). Tests set it to zero.</summary>
        public TimeSpan DelayBetweenRequests { get; set; } = TimeSpan.FromMilliseconds(300);

        private readonly HttpClient _http;
        private readonly PsnOptions _options;
        private readonly ILogger<PsnClient> _logger;
        private readonly PsnTokenStore _tokens;

        public PsnClient(HttpClient http, PsnOptions options, ILogger<PsnClient> logger, PsnTokenStore tokens)
        {
            _http = http;
            _options = options;
            _logger = logger;
            _tokens = tokens;
        }

        public bool Available => _options.ImportAvailable;

        // ---- Public API -------------------------------------------------------------------------------------

        public Task<PsnResult<PsnProfile>> FindProfileAsync(string onlineId, CancellationToken ct = default)
        {
            // psn-api src/user/getProfileFromUserName.ts (legacy profile2 endpoint)
            var url = $"{LegacyUserBase}/{Uri.EscapeDataString(onlineId)}/profile2?fields=npId,onlineId,accountId,avatarUrls";
            return FindProfileCoreAsync(url, ct);
        }

        private async Task<PsnResult<PsnProfile>> FindProfileCoreAsync(string url, CancellationToken ct)
        {
            var result = await GetAsync<PsnProfile?>(url, root =>
            {
                var p = root.GetProperty("profile");
                string? avatar = null;
                if (p.TryGetProperty("avatarUrls", out var avatars) && avatars.ValueKind == JsonValueKind.Array)
                {
                    foreach (var a in avatars.EnumerateArray())
                    {
                        var u = Str(a, "avatarUrl");
                        if (u == null) continue;
                        avatar ??= u;
                        if (Str(a, "size") == "xl") { avatar = u; break; }
                    }
                }
                var accountId = Str(p, "accountId");
                var onlineId = Str(p, "onlineId");
                return accountId == null || onlineId == null ? null : new PsnProfile(accountId, onlineId, avatar);
            }, ct);
            // A profile without ids is not a usable answer.
            if (result.Status == PsnStatus.Ok && result.Value == null) return new(PsnStatus.Unavailable, null);
            return new(result.Status, result.Value);
        }

        public Task<PsnResult<PsnTrophySummary>> GetTrophySummaryAsync(string accountId, CancellationToken ct = default)
        {
            // psn-api src/trophy/user/getUserTrophyProfileSummary.ts
            var url = $"{TrophyBase}/v1/users/{Uri.EscapeDataString(accountId)}/trophySummary";
            return GetAsync(url, root => new PsnTrophySummary(
                Int(root, "trophyLevel"), Int(root, "progress"), Int(root, "tier"), Counts(root.GetProperty("earnedTrophies"))), ct);
        }

        public Task<PsnResult<IReadOnlyList<PsnTrophyTitle>>> GetTrophyTitlesAsync(string accountId, CancellationToken ct = default)
        {
            // psn-api src/trophy/user/getUserTitles.ts
            return GetPagedAsync(
                offset => $"{TrophyBase}/v1/users/{Uri.EscapeDataString(accountId)}/trophyTitles?limit=800&offset={offset}",
                "trophyTitles",
                t => Str(t, "npCommunicationId") is not { } npId ? null : new PsnTrophyTitle(
                    npId,
                    Str(t, "npServiceName") ?? "trophy",
                    Str(t, "trophyTitleName") ?? string.Empty,
                    Str(t, "trophyTitleIconUrl"),
                    SinglePlatform(Str(t, "trophyTitlePlatform")),
                    Int(t, "progress"),
                    Counts(t.GetProperty("earnedTrophies")),
                    Counts(t.GetProperty("definedTrophies")),
                    Date(t, "lastUpdatedDateTime")),
                ct);
        }

        public Task<PsnResult<IReadOnlyList<PsnPlayedTitle>>> GetPlayedTitlesAsync(string accountId, CancellationToken ct = default)
        {
            // psn-api src/user/getUserPlayedGames.ts (gamelist/v2)
            return GetPagedAsync(
                offset => $"{GamesBase}/{Uri.EscapeDataString(accountId)}/titles?categories={Uri.EscapeDataString(PlayedCategories)}&limit=200&offset={offset}",
                "titles",
                t => Str(t, "titleId") is not { } titleId ? null : new PsnPlayedTitle(
                    titleId,
                    Str(t, "name") ?? string.Empty,
                    Str(t, "imageUrl"),
                    PlatformOf(Str(t, "category")),
                    Minutes(Str(t, "playDuration")),
                    Date(t, "lastPlayedDateTime")),
                ct);
        }

        public async Task<PsnResult<IReadOnlyDictionary<string, string>>> GetTrophyListIdsAsync(
            string accountId, IReadOnlyCollection<string> titleIds, CancellationToken ct = default)
        {
            if (!Available) return new(PsnStatus.Unavailable, null);

            var map = new Dictionary<string, string>();
            var firstBatch = true;
            foreach (var batch in titleIds.Distinct().Chunk(TitleIdBatch))
            {
                if (!firstBatch) await PauseAsync(ct);
                firstBatch = false;
                // psn-api src/trophy/user/getUserTrophiesForSpecificTitle.ts (max 5 ids per call)
                var url = $"{TrophyBase}/v1/users/{Uri.EscapeDataString(accountId)}/titles/trophyTitles?npTitleIds={Uri.EscapeDataString(string.Join(",", batch))}";
                var result = await GetAsync(url, root =>
                {
                    var found = new List<KeyValuePair<string, string>>();
                    if (root.TryGetProperty("titles", out var titles) && titles.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var t in titles.EnumerateArray())
                        {
                            var id = Str(t, "npTitleId");
                            if (id == null || !t.TryGetProperty("trophyTitles", out var sets) || sets.ValueKind != JsonValueKind.Array) continue;
                            var first = sets.EnumerateArray().Select(s => Str(s, "npCommunicationId")).FirstOrDefault(s => s != null);
                            if (first != null) found.Add(new(id, first));
                        }
                    }
                    return found;
                }, ct);

                // A batch the player has no trophies for is simply not mapped.
                if (result.Status == PsnStatus.NotFound) continue;
                if (result.Status != PsnStatus.Ok) return new(result.Status, null);
                foreach (var kv in result.Value!) map[kv.Key] = kv.Value;
            }
            return new(PsnStatus.Ok, map);
        }

        public async Task<PsnResult<IReadOnlyList<PsnTrophy>>> GetTitleTrophiesAsync(
            string accountId, string npCommunicationId, string npServiceName, CancellationToken ct = default)
        {
            if (!Available) return new(PsnStatus.Unavailable, null);

            var id = Uri.EscapeDataString(npCommunicationId);
            var service = Uri.EscapeDataString(npServiceName);

            // psn-api src/trophy/title/getTitleTrophies.ts (definitions)
            var defs = await GetPagedAsync(
                o => $"{TrophyBase}/v1/npCommunicationIds/{id}/trophyGroups/all/trophies?npServiceName={service}&limit=800&offset={o}",
                "trophies", t => new Raw(t.Clone()), ct);
            if (defs.Status != PsnStatus.Ok) return new(defs.Status, null);

            // psn-api src/trophy/user/getUserTrophiesEarnedForTitle.ts (earned state)
            var earned = await GetPagedAsync(
                o => $"{TrophyBase}/v1/users/{Uri.EscapeDataString(accountId)}/npCommunicationIds/{id}/trophyGroups/all/trophies?npServiceName={service}&limit=800&offset={o}",
                "trophies", t => new Raw(t.Clone()), ct);
            if (earned.Status != PsnStatus.Ok) return new(earned.Status, null);

            var state = new Dictionary<int, JsonElement>();
            foreach (var e in earned.Value!) state[Int(e.Json, "trophyId")] = e.Json;

            var list = new List<PsnTrophy>();
            foreach (var def in defs.Value!)
            {
                var d = def.Json;
                var trophyId = Int(d, "trophyId");
                var has = state.TryGetValue(trophyId, out var e);
                var isEarned = has && e.TryGetProperty("earned", out var ev) && ev.ValueKind == JsonValueKind.True;
                double? rate = null;
                if (has && Str(e, "trophyEarnedRate") is { } r && double.TryParse(r, NumberStyles.Float, CultureInfo.InvariantCulture, out var rv))
                    rate = rv;
                list.Add(new PsnTrophy(
                    trophyId,
                    Str(d, "trophyName") ?? string.Empty,
                    Str(d, "trophyDetail"),
                    Str(d, "trophyIconUrl"),
                    Str(d, "trophyType") ?? "bronze",
                    (d.TryGetProperty("trophyHidden", out var h) && h.ValueKind == JsonValueKind.True),
                    isEarned,
                    isEarned && has ? Date(e, "earnedDateTime") : null,
                    rate));
            }
            return new(PsnStatus.Ok, list);
        }

        // ---- Requests ---------------------------------------------------------------------------------------

        private sealed record Raw(JsonElement Json);

        private Task PauseAsync(CancellationToken ct) =>
            DelayBetweenRequests > TimeSpan.Zero ? Task.Delay(DelayBetweenRequests, ct) : Task.CompletedTask;

        /// <summary>Items the mapper returns null for (e.g. missing id) are skipped.</summary>
        private async Task<PsnResult<IReadOnlyList<T>>> GetPagedAsync<T>(
            Func<int, string> urlForOffset, string arrayName, Func<JsonElement, T?> map, CancellationToken ct) where T : class
        {
            if (!Available) return new(PsnStatus.Unavailable, null);

            var all = new List<T>();
            var offset = 0;
            while (all.Count < MaxTitles)
            {
                var page = await GetAsync(urlForOffset(offset), root =>
                {
                    var items = new List<T>();
                    if (root.TryGetProperty(arrayName, out var arr) && arr.ValueKind == JsonValueKind.Array)
                        foreach (var item in arr.EnumerateArray()) { if (map(item) is { } m) items.Add(m); }
                    int? next = root.TryGetProperty("nextOffset", out var n) && n.ValueKind == JsonValueKind.Number ? n.GetInt32() : null;
                    return (items, next);
                }, ct);

                if (page.Status != PsnStatus.Ok) return new(page.Status, null);
                all.AddRange(page.Value.items);
                if (page.Value.next is not int nextOffset || nextOffset <= offset || page.Value.items.Count == 0) break;
                offset = nextOffset;
                if (all.Count < MaxTitles) await PauseAsync(ct);
            }
            if (all.Count > MaxTitles) all.RemoveRange(MaxTitles, all.Count - MaxTitles);
            return new(PsnStatus.Ok, all);
        }

        private async Task<PsnResult<T>> GetAsync<T>(string url, Func<JsonElement, T> parse, CancellationToken ct)
        {
            if (!Available) return new(PsnStatus.Unavailable, default);
            try
            {
                for (var attempt = 0; attempt < 2; attempt++)
                {
                    var (auth, token) = await EnsureTokenAsync(ct);
                    if (auth != PsnStatus.Ok) return new(auth, default);

                    using var request = new HttpRequestMessage(HttpMethod.Get, url);
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                    using var response = await _http.SendAsync(request, ct);

                    switch (response.StatusCode)
                    {
                        case HttpStatusCode.Unauthorized:
                            await InvalidateAccessTokenAsync(token!, ct);
                            continue;
                        case HttpStatusCode.Forbidden:
                            return new(PsnStatus.Private, default);
                        case HttpStatusCode.NotFound:
                            return new(PsnStatus.NotFound, default);
                        case HttpStatusCode.TooManyRequests:
                            return new(PsnStatus.RateLimited, default);
                    }
                    if (!response.IsSuccessStatusCode) return new(PsnStatus.Unavailable, default);

                    var body = await response.Content.ReadAsStringAsync(ct);
                    using var doc = JsonDocument.Parse(body);
                    if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("error", out _))
                        return new(PsnStatus.Unavailable, default);
                    return new(PsnStatus.Ok, parse(doc.RootElement));
                }

                _logger.LogWarning("PSN token expired or invalid; renew PSN_NPSSO");
                return new(PsnStatus.Unavailable, default);
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or KeyNotFoundException
                or InvalidOperationException or FormatException or OverflowException
                || (ex is TaskCanceledException && !ct.IsCancellationRequested))
            {
                // Deliberately not logged with the exception: its message could carry request details.
                _logger.LogWarning("PSN request failed ({Kind})", ex.GetType().Name);
                return new(PsnStatus.Unavailable, default);
            }
        }

        // ---- Auth -------------------------------------------------------------------------------------------

        private async Task InvalidateAccessTokenAsync(string rejected, CancellationToken ct)
        {
            await _tokens.Gate.WaitAsync(ct);
            try
            {
                if (_tokens.AccessToken == rejected) _tokens.AccessToken = null;
            }
            finally { _tokens.Gate.Release(); }
        }

        private async Task<(PsnStatus Status, string? Token)> EnsureTokenAsync(CancellationToken ct)
        {
            await _tokens.Gate.WaitAsync(ct);
            try
            {
                var now = DateTime.UtcNow;
                if (_tokens.AccessToken != null && _tokens.AccessExpiresAt - TokenMargin > now)
                    return (PsnStatus.Ok, _tokens.AccessToken);

                if (_tokens.RefreshToken != null && _tokens.RefreshExpiresAt - TokenMargin > now)
                {
                    var refreshed = await RequestTokenAsync(new Dictionary<string, string>
                    {
                        ["refresh_token"] = _tokens.RefreshToken,
                        ["grant_type"] = "refresh_token",
                        ["token_format"] = "jwt",
                        ["scope"] = Scope,
                    }, false, ct);
                    if (refreshed.Status == PsnStatus.Ok) return (PsnStatus.Ok, _tokens.AccessToken);
                    if (refreshed.Status == PsnStatus.RateLimited) return (PsnStatus.RateLimited, null);
                }
                _tokens.AccessToken = null;
                _tokens.RefreshToken = null;

                // psn-api src/authenticate/exchangeNpssoForAccessCode.ts
                var code = await RequestAccessCodeAsync(ct);
                if (code.Status != PsnStatus.Ok) return (code.Status, null);

                // psn-api src/authenticate/exchangeAccessCodeForAuthTokens.ts
                var tokens = await RequestTokenAsync(new Dictionary<string, string>
                {
                    ["code"] = code.Value!,
                    ["redirect_uri"] = RedirectUri,
                    ["grant_type"] = "authorization_code",
                    ["token_format"] = "jwt",
                }, true, ct);
                return tokens.Status == PsnStatus.Ok ? (PsnStatus.Ok, _tokens.AccessToken) : (tokens.Status, null);
            }
            finally { _tokens.Gate.Release(); }
        }

        private async Task<PsnResult<string>> RequestAccessCodeAsync(CancellationToken ct)
        {
            var url = QueryHelpers.AddQueryString($"{AuthBase}/authorize", new Dictionary<string, string?>
            {
                ["access_type"] = "offline",
                ["client_id"] = ClientId,
                ["redirect_uri"] = RedirectUri,
                ["response_type"] = "code",
                ["scope"] = Scope,
            });

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.TryAddWithoutValidation("Cookie", $"npsso={_options.Npsso}");
                using var response = await _http.SendAsync(request, ct);

                if (response.StatusCode == HttpStatusCode.TooManyRequests) return new(PsnStatus.RateLimited, null);

                // Sony answers with a redirect whose Location carries the code; the client must not follow it.
                var location = response.Headers.Location?.OriginalString;
                var q = location?.IndexOf('?') ?? -1;
                if (q >= 0)
                {
                    var query = QueryHelpers.ParseQuery(location![(q + 1)..]);
                    if (query.TryGetValue("code", out var code) && !string.IsNullOrEmpty(code.ToString()))
                        return new(PsnStatus.Ok, code.ToString());
                }

                LogRejected();
                return new(PsnStatus.Unavailable, null);
            }
            catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
            {
                _logger.LogWarning("PSN sign-in request failed ({Kind})", ex.GetType().Name);
                return new(PsnStatus.Unavailable, null);
            }
        }

        /// <summary>Posts to the token endpoint and stores the answer. Never returns or logs the tokens.</summary>
        private async Task<PsnResult<bool>> RequestTokenAsync(Dictionary<string, string> form, bool logRejected, CancellationToken ct)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, $"{AuthBase}/token")
                {
                    Content = new FormUrlEncodedContent(form),
                };
                request.Headers.Authorization = new AuthenticationHeaderValue("Basic", BasicAuth);
                using var response = await _http.SendAsync(request, ct);

                if (response.StatusCode == HttpStatusCode.TooManyRequests) return new(PsnStatus.RateLimited, false);
                if (!response.IsSuccessStatusCode)
                {
                    // Only a rejected NPSSO exchange means the NPSSO needs renewing; a refused refresh grant just falls back to it.
                    if (logRejected && response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.BadRequest)
                        LogRejected();
                    return new(PsnStatus.Unavailable, false);
                }

                using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                var root = doc.RootElement;
                var access = Str(root, "access_token");
                if (access == null) return new(PsnStatus.Unavailable, false);

                var now = DateTime.UtcNow;
                _tokens.AccessToken = access;
                _tokens.AccessExpiresAt = now.AddSeconds(Int(root, "expires_in", 3600));
                _tokens.RefreshToken = Str(root, "refresh_token") ?? _tokens.RefreshToken;
                // Keep the previous expiry when Sony omits it (e.g. on a refresh answer).
                if (root.TryGetProperty("refresh_token_expires_in", out _))
                    _tokens.RefreshExpiresAt = now.AddSeconds(Int(root, "refresh_token_expires_in", 0));
                return new(PsnStatus.Ok, true);
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException
                or FormatException or OverflowException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
            {
                _logger.LogWarning("PSN token request failed ({Kind})", ex.GetType().Name);
                return new(PsnStatus.Unavailable, false);
            }
        }

        private void LogRejected() => _logger.LogWarning("PSN token expired or invalid; renew PSN_NPSSO");

        // ---- JSON helpers -----------------------------------------------------------------------------------

        private static string? Str(JsonElement e, string name) =>
            e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        /// <summary>Reads a number that Sony may send as a JSON number or a string (e.g. trophyLevel).</summary>
        private static int Int(JsonElement e, string name, int fallback = 0)
        {
            if (!e.TryGetProperty(name, out var v)) return fallback;
            if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n)) return n;
            if (v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var s)) return s;
            return fallback;
        }

        private static PsnTrophyCounts Counts(JsonElement e) =>
            new(Int(e, "platinum"), Int(e, "gold"), Int(e, "silver"), Int(e, "bronze"));

        private static DateTime? Date(JsonElement e, string name) =>
            Str(e, name) is { } s && DateTime.TryParse(s, CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d)
                ? DateTime.SpecifyKind(d, DateTimeKind.Utc) : null;

        private static int? Minutes(string? iso)
        {
            if (string.IsNullOrWhiteSpace(iso)) return null;
            try { return (int)Math.Floor(XmlConvert.ToTimeSpan(iso).TotalMinutes); }
            catch (FormatException) { return null; }
            catch (OverflowException) { return null; }
        }

        private static readonly string[] PlatformPreference = { "PS5", "PS4", "PS3", "PSVITA" };

        /// <summary>Sony may send a combined value such as "PS4,PSVITA"; keep one, preferring PS5 > PS4 > PS3 > PSVITA.</summary>
        private static string SinglePlatform(string? platform)
        {
            if (string.IsNullOrWhiteSpace(platform)) return string.Empty;
            var parts = platform.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(p => p.ToUpperInvariant()).ToList();
            return PlatformPreference.FirstOrDefault(parts.Contains) ?? parts.FirstOrDefault() ?? string.Empty;
        }

        private static string PlatformOf(string? category) => category switch
        {
            "ps5_native_game" => "PS5",
            "ps4_game" => "PS4",
            _ => category ?? string.Empty,
        };
    }
}
