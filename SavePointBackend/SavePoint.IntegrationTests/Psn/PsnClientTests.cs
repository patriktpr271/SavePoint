using System.Net;
using System.Text;
using Microsoft.Extensions.Logging;
using SavePoint.Common.Dtos.Psn;
using SavePoint.Host.Services.Psn;

namespace SavePoint.IntegrationTests.Psn
{
    /// <summary>Sony's answers are faked (shaped like psn-api's); nothing here calls Sony.</summary>
    public class PsnClientTests
    {
        private const string FakeNpsso = "FAKE-NPSSO-VALUE-0123456789";
        private const string AccessToken = "fake-access-token-abc";
        private const string RefreshToken = "fake-refresh-token-xyz";

        private sealed class FakeHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;
            public List<HttpRequestMessage> Requests { get; } = new();
            /// <summary>Request bodies, captured when sent (the content is disposed afterwards).</summary>
            public List<string> Bodies { get; } = new();
            public FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) => _respond = respond;

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            {
                Requests.Add(request);
                Bodies.Add(request.Content == null ? "" : request.Content.ReadAsStringAsync(ct).GetAwaiter().GetResult());
                return Task.FromResult(_respond(request));
            }

            public int Count(string pathPart) => Requests.Count(r => r.RequestUri!.AbsoluteUri.Contains(pathPart));
        }

        private sealed class CapturingLogger : ILogger<PsnClient>
        {
            public StringBuilder Text { get; } = new();
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                Text.AppendLine(formatter(state, exception));
                if (exception != null) Text.AppendLine(exception.ToString());
            }
        }

        private static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
            new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

        private static HttpResponseMessage Auth(HttpRequestMessage r)
        {
            var url = r.RequestUri!.AbsoluteUri;
            if (url.Contains("/oauth/authorize"))
            {
                var resp = new HttpResponseMessage(HttpStatusCode.Found);
                resp.Headers.TryAddWithoutValidation("Location", "com.scee.psxandroid.scecompcall://redirect/?code=v3.fakecode&cid=abc");
                return resp;
            }
            return Json($$"""{"access_token":"{{AccessToken}}","expires_in":3600,"refresh_token":"{{RefreshToken}}","refresh_token_expires_in":5184000,"token_type":"bearer","scope":"psn:mobile.v2.core psn:clientapp"}""");
        }

        private static bool IsAuth(HttpRequestMessage r) => r.RequestUri!.Host == "ca.account.sony.com";

        private static (PsnClient Client, FakeHandler Handler, CapturingLogger Log) Create(
            Func<HttpRequestMessage, HttpResponseMessage> api, string npsso = FakeNpsso, TimeSpan? delay = null)
        {
            var handler = new FakeHandler(r => IsAuth(r) ? Auth(r) : api(r));
            var log = new CapturingLogger();
            var client = new PsnClient(new HttpClient(handler), new PsnOptions { Npsso = npsso }, log, new PsnTokenStore())
            {
                DelayBetweenRequests = delay ?? TimeSpan.Zero,
            };
            return (client, handler, log);
        }

        private static HttpResponseMessage TrophyListIdsAnswer(HttpRequestMessage r)
        {
            var ids = Uri.UnescapeDataString(r.RequestUri!.Query).Split("npTitleIds=")[1].Split('&')[0].Split(',');
            var titles = string.Join(",", ids.Select(i => $$"""{"npTitleId":"{{i}}","trophyTitles":[{"npServiceName":"trophy","npCommunicationId":"NPWR_{{i}}","trophyTitleName":"x"}]}"""));
            return Json($$"""{"titles":[{{titles}}]}""");
        }

        [Fact]
        public async Task TrophyListIds_WaitsBetweenBatches()
        {
            var (client, _, _) = Create(TrophyListIdsAnswer, delay: TimeSpan.FromMilliseconds(200));
            var ids = Enumerable.Range(1, 7).Select(i => $"CUSA0000{i}_00").ToList();

            var watch = System.Diagnostics.Stopwatch.StartNew();
            var result = await client.GetTrophyListIdsAsync("123", ids);
            watch.Stop();

            result.Status.Should().Be(PsnStatus.Ok);
            watch.Elapsed.Should().BeGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(190));
        }

        [Fact]
        public async Task PagedList_WaitsBetweenPages()
        {
            var (client, handler, _) = Create(r => r.RequestUri!.Query.Contains("offset=1")
                ? Json("""{"titles":[{"titleId":"CUSA00002_00","name":"B","category":"ps4_game"}]}""")
                : Json("""{"titles":[{"titleId":"CUSA00001_00","name":"A","category":"ps4_game"}],"nextOffset":1}"""),
                delay: TimeSpan.FromMilliseconds(200));

            var watch = System.Diagnostics.Stopwatch.StartNew();
            var result = await client.GetPlayedTitlesAsync("123");
            watch.Stop();

            result.Value.Should().HaveCount(2);
            watch.Elapsed.Should().BeGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(190));
        }

        [Fact]
        public async Task NoNpsso_IsUnavailable_WithoutCallingSony()
        {
            var (client, handler, _) = Create(_ => Json("{}"), npsso: "");

            client.Available.Should().BeFalse();
            (await client.FindProfileAsync("x")).Status.Should().Be(PsnStatus.Unavailable);
            (await client.GetTrophySummaryAsync("1")).Status.Should().Be(PsnStatus.Unavailable);
            (await client.GetTrophyTitlesAsync("1")).Status.Should().Be(PsnStatus.Unavailable);
            (await client.GetPlayedTitlesAsync("1")).Status.Should().Be(PsnStatus.Unavailable);
            (await client.GetTrophyListIdsAsync("1", new[] { "CUSA1" })).Status.Should().Be(PsnStatus.Unavailable);
            (await client.GetTitleTrophiesAsync("1", "NPWR1_00", "trophy")).Status.Should().Be(PsnStatus.Unavailable);
            handler.Requests.Should().BeEmpty();
        }

        [Fact]
        public async Task Auth_ExchangesNpssoOnce_AndReusesToken()
        {
            var (client, handler, _) = Create(_ => Json("""{"trophyLevel":"100","progress":50,"tier":2,"earnedTrophies":{"bronze":1,"silver":2,"gold":3,"platinum":4}}"""));

            (await client.GetTrophySummaryAsync("123")).Status.Should().Be(PsnStatus.Ok);
            (await client.GetTrophySummaryAsync("123")).Status.Should().Be(PsnStatus.Ok);

            handler.Count("/oauth/authorize").Should().Be(1);
            handler.Count("/oauth/token").Should().Be(1);
            var authorize = handler.Requests.First(r => r.RequestUri!.AbsoluteUri.Contains("/oauth/authorize"));
            authorize.Headers.GetValues("Cookie").Single().Should().Be("npsso=" + FakeNpsso);
            var api = handler.Requests.Last();
            api.Headers.Authorization!.Scheme.Should().Be("Bearer");
            api.Headers.Authorization.Parameter.Should().Be(AccessToken);
        }

        [Fact]
        public async Task TrophySummary_ReadsLevelAndCounts()
        {
            var (client, _, _) = Create(_ => Json("""{"accountId":"123","trophyLevel":"312","progress":44,"tier":4,"earnedTrophies":{"bronze":10,"silver":8,"gold":6,"platinum":2}}"""));

            var result = await client.GetTrophySummaryAsync("123");

            result.Value.Should().Be(new PsnTrophySummary(312, 44, 4, new PsnTrophyCounts(2, 6, 8, 10)));
        }

        [Fact]
        public async Task FindProfile_UnknownName_IsNotFound()
        {
            var (client, _, _) = Create(_ => Json("""{"error":{"code":2105356,"message":"User not found"}}""", HttpStatusCode.NotFound));

            var result = await client.FindProfileAsync("nobody");

            result.Status.Should().Be(PsnStatus.NotFound);
            result.Value.Should().BeNull();
        }

        [Fact]
        public async Task FindProfile_ReadsAccountIdAndAvatar()
        {
            var (client, handler, _) = Create(_ => Json("""
                {"profile":{"onlineId":"Hakoom","accountId":"1802043923080044029","npId":"abc",
                 "avatarUrls":[{"size":"s","avatarUrl":"https://img/s.png"},{"size":"xl","avatarUrl":"https://img/xl.png"}]}}
                """));

            var result = await client.FindProfileAsync("hakoom");

            result.Status.Should().Be(PsnStatus.Ok);
            result.Value.Should().Be(new PsnProfile("1802043923080044029", "Hakoom", "https://img/xl.png"));
            handler.Requests.Last().RequestUri!.AbsoluteUri.Should().Contain("/hakoom/profile2");
        }

        [Fact]
        public async Task TrophyTitles_ReadsPagesAndCounts()
        {
            var (client, handler, _) = Create(r =>
            {
                var offset = r.RequestUri!.Query.Contains("offset=2") ? 2 : 0;
                return offset == 0
                    ? Json("""
                        {"trophyTitles":[
                          {"npServiceName":"trophy2","npCommunicationId":"NPWR20000_00","trophyTitleName":"Astro Bot","trophyTitleIconUrl":"https://img/a.png","trophyTitlePlatform":"PS5","progress":100,
                           "definedTrophies":{"bronze":30,"silver":10,"gold":5,"platinum":1},"earnedTrophies":{"bronze":30,"silver":10,"gold":5,"platinum":1},"lastUpdatedDateTime":"2025-01-02T03:04:05Z"},
                          {"npServiceName":"trophy","npCommunicationId":"NPWR10000_00","trophyTitleName":"Bloodborne","trophyTitleIconUrl":"https://img/b.png","trophyTitlePlatform":"PS4","progress":40,
                           "definedTrophies":{"bronze":20,"silver":10,"gold":5,"platinum":1},"earnedTrophies":{"bronze":8,"silver":2,"gold":0,"platinum":0},"lastUpdatedDateTime":"2024-06-01T00:00:00Z"}
                        ],"totalItemCount":3,"nextOffset":2}
                        """)
                    : Json("""
                        {"trophyTitles":[
                          {"npServiceName":"trophy","npCommunicationId":"NPWR30000_00","trophyTitleName":"Third","trophyTitleIconUrl":"https://img/c.png","trophyTitlePlatform":"PS4,PSVITA","progress":0,
                           "definedTrophies":{"bronze":1,"silver":0,"gold":0,"platinum":0},"earnedTrophies":{"bronze":0,"silver":0,"gold":0,"platinum":0},"lastUpdatedDateTime":"2020-01-01T00:00:00Z"}
                        ],"totalItemCount":3}
                        """);
            });

            var result = await client.GetTrophyTitlesAsync("123");

            result.Status.Should().Be(PsnStatus.Ok);
            result.Value!.Select(t => t.Name).Should().Equal("Astro Bot", "Bloodborne", "Third");
            var astro = result.Value![0];
            astro.NpServiceName.Should().Be("trophy2");
            astro.NpCommunicationId.Should().Be("NPWR20000_00");
            astro.Earned.Platinum.Should().Be(1);
            astro.Defined.Bronze.Should().Be(30);
            astro.Platform.Should().Be("PS5");
            result.Value![2].Platform.Should().Be("PS4"); // "PS4,PSVITA" from Sony: one value, PS5 > PS4 > PS3 > PSVITA
            astro.LastUpdatedAt.Should().Be(new DateTime(2025, 1, 2, 3, 4, 5, DateTimeKind.Utc));
            handler.Requests.Count(r => r.RequestUri!.AbsolutePath.EndsWith("/trophyTitles")).Should().Be(2);
        }

        [Fact]
        public async Task TrophyTitles_Private_IsPrivate()
        {
            var (client, _, _) = Create(_ => Json("""{"error":{"code":2240526,"message":"Access is not allowed"}}""", HttpStatusCode.Forbidden));

            var result = await client.GetTrophyTitlesAsync("123");

            result.Status.Should().Be(PsnStatus.Private);
            result.Value.Should().BeNull();
        }

        [Fact]
        public async Task PlayedTitles_ParsesIsoDuration()
        {
            var (client, handler, _) = Create(_ => Json("""
                {"titles":[
                  {"titleId":"PPSA01234_00","name":"Game A","imageUrl":"https://img/a.png","category":"ps5_native_game","service":"none","playCount":5,
                   "firstPlayedDateTime":"2024-01-01T00:00:00.000Z","lastPlayedDateTime":"2024-03-04T05:06:07.890Z","playDuration":"PT12H30M5S"},
                  {"titleId":"CUSA09999_00","name":"Game B","imageUrl":"https://img/b.png","category":"ps4_game","service":"none","playCount":1,
                   "firstPlayedDateTime":"2023-01-01T00:00:00.000Z","lastPlayedDateTime":"2023-01-01T01:00:00.000Z"}
                ],"totalItemCount":2}
                """));

            var result = await client.GetPlayedTitlesAsync("123");

            result.Status.Should().Be(PsnStatus.Ok);
            result.Value![0].PlaytimeMinutes.Should().Be(750);
            result.Value![0].Platform.Should().Be("PS5");
            result.Value![0].LastPlayedAt!.Value.Date.Should().Be(new DateTime(2024, 3, 4));
            result.Value![1].PlaytimeMinutes.Should().BeNull();
            result.Value![1].Platform.Should().Be("PS4");
            var query = handler.Requests.Last().RequestUri!.Query;
            query.Should().Contain("categories=ps4_game%2Cps5_native_game");
        }

        [Fact]
        public async Task TrophyListIds_BatchesOfFive()
        {
            var (client, handler, _) = Create(r =>
            {
                var ids = Uri.UnescapeDataString(r.RequestUri!.Query).Split("npTitleIds=")[1].Split('&')[0].Split(',');
                var titles = string.Join(",", ids.Select(i => $$"""{"npTitleId":"{{i}}","trophyTitles":[{"npServiceName":"trophy","npCommunicationId":"NPWR_{{i}}","trophyTitleName":"x"}]}"""));
                return Json($$"""{"titles":[{{titles}}]}""");
            });

            var ids = Enumerable.Range(1, 7).Select(i => $"CUSA0000{i}_00").ToList();
            var result = await client.GetTrophyListIdsAsync("123", ids);

            result.Status.Should().Be(PsnStatus.Ok);
            result.Value.Should().HaveCount(7);
            result.Value!["CUSA00003_00"].Should().Be("NPWR_CUSA00003_00");
            handler.Requests.Count(r => r.RequestUri!.AbsoluteUri.Contains("/titles/trophyTitles")).Should().Be(2);
        }

        [Fact]
        public async Task TitleTrophies_JoinsDefinitionsWithEarnedState()
        {
            var (client, handler, _) = Create(r => r.RequestUri!.AbsolutePath.Contains("/users/")
                ? Json("""{"trophies":[{"trophyId":0,"trophyHidden":false,"trophyType":"platinum","earned":true,"earnedDateTime":"2024-05-06T07:08:09Z","trophyEarnedRate":"1.5"},{"trophyId":1,"trophyHidden":true,"trophyType":"bronze","earned":false,"trophyEarnedRate":"60.2"}],"totalItemCount":2}""")
                : Json("""{"trophies":[{"trophyId":0,"trophyHidden":false,"trophyType":"platinum","trophyName":"All done","trophyDetail":"Get all","trophyIconUrl":"https://img/t0.png"},{"trophyId":1,"trophyHidden":true,"trophyType":"bronze","trophyName":"Secret","trophyDetail":"Shh","trophyIconUrl":"https://img/t1.png"}],"totalItemCount":2}"""));

            var result = await client.GetTitleTrophiesAsync("123", "NPWR20000_00", "trophy2");

            result.Status.Should().Be(PsnStatus.Ok);
            result.Value.Should().HaveCount(2);
            result.Value![0].Should().Be(new PsnTrophy(0, "All done", "Get all", "https://img/t0.png", "platinum", false, true,
                new DateTime(2024, 5, 6, 7, 8, 9, DateTimeKind.Utc), 1.5));
            result.Value![1].Earned.Should().BeFalse();
            result.Value![1].Hidden.Should().BeTrue();
            result.Value![1].EarnedAt.Should().BeNull();
            handler.Requests.Last().RequestUri!.Query.Should().Contain("npServiceName=trophy2");
        }

        [Fact]
        public async Task TooManyRequests_IsRateLimited()
        {
            var (client, _, _) = Create(_ => Json("{}", HttpStatusCode.TooManyRequests));

            (await client.GetTrophyTitlesAsync("123")).Status.Should().Be(PsnStatus.RateLimited);
        }

        [Fact]
        public async Task ServerError_IsUnavailable_AndNothingEscapes()
        {
            var (client, _, _) = Create(_ => throw new HttpRequestException("boom"));

            (await client.GetTrophyTitlesAsync("123")).Status.Should().Be(PsnStatus.Unavailable);
        }

        [Fact]
        public async Task ExpiredToken_IsUnavailable_AndLogDoesNotContainToken()
        {
            var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent("{}") });
            var log = new CapturingLogger();
            var client = new PsnClient(new HttpClient(handler), new PsnOptions { Npsso = FakeNpsso }, log, new PsnTokenStore()) { DelayBetweenRequests = TimeSpan.Zero };

            var result = await client.GetTrophyTitlesAsync("123");

            result.Status.Should().Be(PsnStatus.Unavailable);
            log.Text.ToString().Should().Contain("renew PSN_NPSSO");
            log.Text.ToString().Should().NotContain(FakeNpsso);
            log.Text.ToString().Should().NotContain("v3.fakecode");
        }

        [Fact]
        public async Task FindProfile_WithoutAccountId_IsUnavailable()
        {
            var (client, _, _) = Create(_ => Json("""{"profile":{"onlineId":"Hakoom","avatarUrls":[]}}"""));

            var result = await client.FindProfileAsync("hakoom");

            result.Status.Should().Be(PsnStatus.Unavailable);
            result.Value.Should().BeNull();
        }

        [Fact]
        public async Task TrophyTitles_ItemWithoutId_IsSkipped()
        {
            const string counts = """{"bronze":1,"silver":0,"gold":0,"platinum":0}""";
            var (client, _, _) = Create(_ => Json($$"""
                {"trophyTitles":[
                  {"npServiceName":"trophy","trophyTitleName":"No id","trophyTitlePlatform":"PS4","progress":0,"definedTrophies":{{counts}},"earnedTrophies":{{counts}}},
                  {"npServiceName":"trophy","npCommunicationId":"NPWR1_00","trophyTitleName":"Has id","trophyTitlePlatform":"PS4","progress":0,"definedTrophies":{{counts}},"earnedTrophies":{{counts}}}
                ],"totalItemCount":2}
                """));

            var result = await client.GetTrophyTitlesAsync("123");

            result.Status.Should().Be(PsnStatus.Ok);
            result.Value!.Select(t => t.Name).Should().Equal("Has id");
        }

        private static HttpResponseMessage CountedToken(int n) =>
            Json($$"""{"access_token":"access-{{n}}","expires_in":3600,"refresh_token":"refresh-{{n}}","refresh_token_expires_in":5184000}""");

        [Fact]
        public async Task Api401_RefreshesWithRefreshToken_AndRetries()
        {
            var tokens = 0;
            var apiCalls = 0;
            var handler = new FakeHandler(r =>
            {
                if (r.RequestUri!.AbsoluteUri.Contains("/oauth/authorize"))
                {
                    var resp = new HttpResponseMessage(HttpStatusCode.Found);
                    resp.Headers.TryAddWithoutValidation("Location", "com.scee.psxandroid.scecompcall://redirect/?code=v3.fakecode");
                    return resp;
                }
                if (r.RequestUri.AbsoluteUri.Contains("/oauth/token")) return CountedToken(++tokens);
                return ++apiCalls == 1
                    ? Json("{}", HttpStatusCode.Unauthorized)
                    : Json("""{"trophyLevel":"1","progress":0,"tier":1,"earnedTrophies":{"bronze":0,"silver":0,"gold":0,"platinum":0}}""");
            });
            var log = new CapturingLogger();
            var client = new PsnClient(new HttpClient(handler), new PsnOptions { Npsso = FakeNpsso }, log, new PsnTokenStore()) { DelayBetweenRequests = TimeSpan.Zero };

            var result = await client.GetTrophySummaryAsync("123");

            result.Status.Should().Be(PsnStatus.Ok);
            handler.Count("/oauth/authorize").Should().Be(1);
            handler.Count("/oauth/token").Should().Be(2);
            handler.Bodies.Should().Contain(b => b.Contains("grant_type=refresh_token") && b.Contains("refresh_token=refresh-1"));
            handler.Requests.Last().Headers.Authorization!.Parameter.Should().Be("access-2");
            log.Text.ToString().Should().BeEmpty();
        }

        [Fact]
        public async Task RefreshRejected_FallsBackToNpsso_WithoutRenewWarning()
        {
            var tokens = 0;
            var apiCalls = 0;
            var handler = new FakeHandler(r =>
            {
                if (r.RequestUri!.AbsoluteUri.Contains("/oauth/authorize"))
                {
                    var resp = new HttpResponseMessage(HttpStatusCode.Found);
                    resp.Headers.TryAddWithoutValidation("Location", "com.scee.psxandroid.scecompcall://redirect/?code=v3.fakecode");
                    return resp;
                }
                if (r.RequestUri.AbsoluteUri.Contains("/oauth/token"))
                {
                    // By call order: 1st = code exchange, 2nd = refresh grant (rejected), 3rd = code exchange again.
                    return ++tokens == 2 ? Json("{}", HttpStatusCode.BadRequest) : CountedToken(tokens);
                }
                return ++apiCalls == 1
                    ? Json("{}", HttpStatusCode.Unauthorized)
                    : Json("""{"trophyLevel":"1","progress":0,"tier":1,"earnedTrophies":{"bronze":0,"silver":0,"gold":0,"platinum":0}}""");
            });
            var log = new CapturingLogger();
            var client = new PsnClient(new HttpClient(handler), new PsnOptions { Npsso = FakeNpsso }, log, new PsnTokenStore()) { DelayBetweenRequests = TimeSpan.Zero };

            var result = await client.GetTrophySummaryAsync("123");

            result.Status.Should().Be(PsnStatus.Ok);
            handler.Count("/oauth/authorize").Should().Be(2);
            handler.Bodies.Should().Contain(b => b.Contains("grant_type=refresh_token"));
            handler.Requests.Last().Headers.Authorization!.Parameter.Should().Be("access-3");
            log.Text.ToString().Should().NotContain("renew PSN_NPSSO");
        }

        [Fact]
        public async Task FindProfile_WithoutOnlineId_IsUnavailable()
        {
            var (client, _, _) = Create(_ => Json("""{"profile":{"accountId":"123","avatarUrls":[]}}"""));

            (await client.FindProfileAsync("hakoom")).Status.Should().Be(PsnStatus.Unavailable);
        }

        [Fact]
        public async Task PlayedTitles_ItemWithoutId_IsSkipped()
        {
            var (client, _, _) = Create(_ => Json("""
                {"titles":[
                  {"name":"No id","category":"ps4_game","playDuration":"PT1H"},
                  {"titleId":"CUSA1_00","name":"Has id","category":"ps4_game","playDuration":"PT1H"}
                ],"totalItemCount":2}
                """));

            var result = await client.GetPlayedTitlesAsync("123");

            result.Status.Should().Be(PsnStatus.Ok);
            result.Value!.Select(t => t.Name).Should().Equal("Has id");
        }

        [Fact]
        public async Task Refresh_WithoutRefreshExpiry_KeepsPreviousExpiry()
        {
            var tokens = 0;
            var handler = new FakeHandler(r =>
            {
                var url = r.RequestUri!.AbsoluteUri;
                if (url.Contains("/oauth/authorize"))
                {
                    var resp = new HttpResponseMessage(HttpStatusCode.Found);
                    resp.Headers.TryAddWithoutValidation("Location", "com.scee.psxandroid.scecompcall://redirect/?code=v3.fakecode");
                    return resp;
                }
                if (url.Contains("/oauth/token"))
                {
                    // expires_in 1 means the access token is always treated as expired (60 s safety margin).
                    return ++tokens == 1
                        ? Json("""{"access_token":"access-1","expires_in":1,"refresh_token":"refresh-1","refresh_token_expires_in":5184000}""")
                        : Json($$"""{"access_token":"access-{{tokens}}","expires_in":1}""");
                }
                return Json("""{"trophyLevel":"1","progress":0,"tier":1,"earnedTrophies":{"bronze":0,"silver":0,"gold":0,"platinum":0}}""");
            });
            var client = new PsnClient(new HttpClient(handler), new PsnOptions { Npsso = FakeNpsso }, new CapturingLogger(), new PsnTokenStore()) { DelayBetweenRequests = TimeSpan.Zero };

            for (var i = 0; i < 3; i++)
                (await client.GetTrophySummaryAsync("123")).Status.Should().Be(PsnStatus.Ok);

            // Call 1: NPSSO exchange. Calls 2 and 3: refresh grant, even after a refresh answer without refresh_token_expires_in.
            handler.Count("/oauth/authorize").Should().Be(1);
            handler.Bodies.Count(b => b.Contains("grant_type=refresh_token")).Should().Be(2);
        }
    }
}
