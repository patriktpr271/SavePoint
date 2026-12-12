using System.Net;
using SavePoint.Host.Services.Steam;

namespace SavePoint.IntegrationTests.Steam
{
    /// <summary>Steam's answers are faked; these check what SavePoint accepts and how it reads them.</summary>
    public class SteamClientTests
    {
        private const string ReturnTo = "https://savepoint.test/api/steam/link/callback?state=abc";
        private const string SteamId = "76561197960287930";

        private sealed class FakeHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;
            public List<HttpRequestMessage> Requests { get; } = new();
            public FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) => _respond = respond;

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            {
                Requests.Add(request);
                return Task.FromResult(_respond(request));
            }
        }

        private static (SteamClient Client, FakeHandler Handler) Create(string body, string apiKey = "key")
        {
            var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
            return (new SteamClient(new HttpClient(handler), new SteamOptions { ApiKey = apiKey }), handler);
        }

        private static Dictionary<string, string> SteamAnswer(string? claimedId = null, string returnTo = ReturnTo)
        {
            claimedId ??= $"https://steamcommunity.com/openid/id/{SteamId}";
            return new Dictionary<string, string>
            {
                ["openid.ns"] = "http://specs.openid.net/auth/2.0",
                ["openid.mode"] = "id_res",
                ["openid.op_endpoint"] = SteamClient.OpenIdEndpoint,
                ["openid.claimed_id"] = claimedId,
                ["openid.identity"] = claimedId,
                ["openid.return_to"] = returnTo,
                ["openid.response_nonce"] = "2026-12-05T10:00:00Zabc",
                ["openid.assoc_handle"] = "1234567890",
                ["openid.signed"] = "signed,op_endpoint,claimed_id,identity,return_to,response_nonce,assoc_handle",
                ["openid.sig"] = "sig=",
            };
        }

        [Fact]
        public async Task Verify_SteamConfirms_ReturnsSteamId()
        {
            var (client, handler) = Create("ns:http://specs.openid.net/auth/2.0\nis_valid:true\n");

            var result = await client.VerifyAsync(SteamAnswer(), ReturnTo);

            result.Should().Be(SteamId);
            var form = await handler.Requests.Single().Content!.ReadAsStringAsync();
            form.Should().Contain("openid.mode=check_authentication");
        }

        [Fact]
        public async Task Verify_SteamRejects_ReturnsNull()
        {
            var (client, _) = Create("ns:http://specs.openid.net/auth/2.0\nis_valid:false\n");

            (await client.VerifyAsync(SteamAnswer(), ReturnTo)).Should().BeNull();
        }

        [Theory]
        [InlineData("https://evil.example/openid/id/76561197960287930")]
        [InlineData("https://steamcommunity.com/openid/id/123")]
        public async Task Verify_ForeignOrMalformedClaimedId_IsRejectedWithoutAskingSteam(string claimedId)
        {
            var (client, handler) = Create("is_valid:true");

            (await client.VerifyAsync(SteamAnswer(claimedId), ReturnTo)).Should().BeNull();
            handler.Requests.Should().BeEmpty();
        }

        [Fact]
        public async Task Verify_AnswerMeantForAnotherAddress_IsRejected()
        {
            var (client, handler) = Create("is_valid:true");

            var answer = SteamAnswer(returnTo: "https://savepoint.test/api/steam/link/callback?state=other");
            (await client.VerifyAsync(answer, ReturnTo)).Should().BeNull();
            handler.Requests.Should().BeEmpty();
        }

        [Fact]
        public async Task OwnedGames_PublicLibrary_ReturnsAppIds()
        {
            var (client, _) = Create("""{"response":{"game_count":2,"games":[{"appid":730,"playtime_forever":125,"playtime_2weeks":40,"rtime_last_played":1733400000},{"appid":570,"rtime_last_played":0}]}}""");

            var games = (await client.GetOwnedGamesAsync(SteamId))!;

            games.Select(g => g.AppId).Should().Equal(730, 570);
            games[0].PlaytimeMinutes.Should().Be(125);
            games[0].Playtime2WeeksMinutes.Should().Be(40);
            games[1].Playtime2WeeksMinutes.Should().Be(0);
            games[0].LastPlayedAt.Should().Be(DateTimeOffset.FromUnixTimeSeconds(1733400000).UtcDateTime);
            games[1].LastPlayedAt.Should().BeNull();
        }

        [Fact]
        public async Task OwnedGames_PrivateLibrary_ReturnsNull()
        {
            var (client, _) = Create("""{"response":{}}""");

            (await client.GetOwnedGamesAsync(SteamId)).Should().BeNull();
        }

        [Fact]
        public async Task OwnedGames_NoApiKey_Throws()
        {
            var (client, _) = Create("{}", apiKey: "");

            var act = () => client.GetOwnedGamesAsync(SteamId);
            await act.Should().ThrowAsync<SteamUnavailableException>();
        }
    }
}

namespace SavePoint.IntegrationTests.Steam
{
    public class SteamStoreDetailsTests
    {
        private sealed class Handler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;
            public Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) => _respond = respond;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
                Task.FromResult(_respond(request));
        }

        private const string Body = """
            {"620":{"success":true,"data":{"type":"game","name":"Portal 2",
              "short_description":"The &quot;Perpetual Testing Initiative&quot; <b>expands</b> Portal 2.",
              "header_image":"https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/620/header.jpg",
              "developers":["Valve"],"publishers":["Valve"],
              "platforms":{"windows":true,"mac":true,"linux":false},
              "genres":[{"id":"1","description":"Action"},{"id":"25","description":"Adventure"}],
              "release_date":{"coming_soon":false,"date":"Apr 18, 2011"}}}}
            """;

        private static SteamClient Client(HttpStatusCode portraitStatus, string body = Body, HttpStatusCode status = HttpStatusCode.OK) =>
            new(new HttpClient(new Handler(req => req.Method == HttpMethod.Head
                ? new HttpResponseMessage(portraitStatus)
                : new HttpResponseMessage(status) { Content = new StringContent(body) })), new SteamOptions());

        [Fact]
        public async Task Details_AreReadIntoSavePointFields()
        {
            var app = await Client(HttpStatusCode.OK).GetAppDetailsAsync(620);

            app.Should().NotBeNull();
            app!.Type.Should().Be("game");
            app.Name.Should().Be("Portal 2");
            app.ShortDescription.Should().Be("The \"Perpetual Testing Initiative\" expands Portal 2.");
            app.ReleaseDate.Should().Be(new DateTime(2011, 4, 18, 0, 0, 0, DateTimeKind.Utc));
            app.Developers.Should().Equal("Valve");
            app.Genres.Should().Equal("Action", "Adventure");
            app.Windows.Should().BeTrue();
            app.Linux.Should().BeFalse();
            app.CoverUrl.Should().EndWith("/620/library_600x900.jpg");
        }

        [Fact]
        public async Task ContentDescriptors_AreRead()
        {
            const string body = """
                {"620":{"success":true,"data":{"type":"game","name":"Adult Game",
                  "content_descriptors":{"ids":[1,3],"notes":"Sexual content."}}}}
                """;

            var app = await Client(HttpStatusCode.OK, body).GetAppDetailsAsync(620);

            app!.ContentDescriptorIds.Should().Equal(1, 3);
        }

        [Fact]
        public async Task NoContentDescriptors_GivesAnEmptyList()
        {
            var app = await Client(HttpStatusCode.OK).GetAppDetailsAsync(620);

            app!.ContentDescriptorIds.Should().BeEmpty();
        }

        [Fact]
        public async Task NoPortraitImage_FallsBackToTheHeader()
        {
            var app = await Client(HttpStatusCode.NotFound).GetAppDetailsAsync(620);

            app!.CoverUrl.Should().EndWith("/620/header.jpg");
        }

        [Fact]
        public async Task RemovedApp_ReturnsNull()
        {
            var app = await Client(HttpStatusCode.OK, """{"620":{"success":false}}""").GetAppDetailsAsync(620);

            app.Should().BeNull();
        }

        [Fact]
        public async Task RateLimited_Throws()
        {
            var act = () => Client(HttpStatusCode.OK, "", HttpStatusCode.TooManyRequests).GetAppDetailsAsync(620);

            await act.Should().ThrowAsync<SavePoint.BusinessLogic.Services.Interfaces.SteamRateLimitedException>();
        }
    }
}

namespace SavePoint.IntegrationTests.Steam
{
    public class SteamAchievementsClientTests
    {
        private sealed class Handler : HttpMessageHandler
        {
            private readonly HttpStatusCode _status;
            private readonly string _body;
            public Handler(HttpStatusCode status, string body) { _status = status; _body = body; }
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
                Task.FromResult(new HttpResponseMessage(_status) { Content = new StringContent(_body) });
        }

        private static SteamClient Client(string body, HttpStatusCode status = HttpStatusCode.OK) =>
            new(new HttpClient(new Handler(status, body)), new SteamOptions { ApiKey = "key" });

        [Fact]
        public async Task PlayerAchievements_AreRead()
        {
            var result = await Client("""{"playerstats":{"success":true,"achievements":[{"apiname":"A","achieved":1,"unlocktime":1700000000},{"apiname":"B","achieved":0,"unlocktime":0}]}}""")
                .GetPlayerAchievementsAsync("1", 10);

            result.Status.Should().Be(SavePoint.BusinessLogic.Services.Interfaces.SteamAchievementsStatus.Ok);
            result.Achievements.Should().HaveCount(2);
            result.Achievements[0].Achieved.Should().BeTrue();
            result.Achievements[0].UnlockedAt.Should().Be(DateTimeOffset.FromUnixTimeSeconds(1700000000).UtcDateTime);
            result.Achievements[1].UnlockedAt.Should().BeNull();
        }

        [Theory]
        [InlineData(HttpStatusCode.BadRequest, """{"playerstats":{"error":"Requested app has no stats","success":false}}""", "NoAchievements")]
        [InlineData(HttpStatusCode.Forbidden, """{"playerstats":{"error":"Profile is not public","success":false}}""", "Private")]
        [InlineData(HttpStatusCode.OK, """{"playerstats":{"success":true}}""", "NoAchievements")]
        [InlineData(HttpStatusCode.TooManyRequests, "<html>slow down</html>", "Unavailable")]
        public async Task PlayerAchievements_ErrorsMapToStatus(HttpStatusCode status, string body, string expected)
        {
            var result = await Client(body, status).GetPlayerAchievementsAsync("1", 10);

            result.Status.ToString().Should().Be(expected);
        }

        [Fact]
        public async Task Schema_AndPercentages_AreRead()
        {
            var schema = await Client("""{"game":{"availableGameStats":{"achievements":[{"name":"A","displayName":"Alpha","hidden":1,"description":"d","icon":"i.jpg","icongray":"g.jpg"}]}}}""")
                .GetAchievementSchemaAsync(10);
            var percents = await Client("""{"achievementpercentages":{"achievements":[{"name":"A","percent":"12.5"},{"name":"B","percent":3.25}]}}""")
                .GetGlobalAchievementPercentagesAsync(10);

            schema.Should().ContainSingle().Which.Should().Match<SavePoint.Common.Dtos.Steam.SteamAchievementDefinition>(a => a.DisplayName == "Alpha" && a.Hidden && a.IconGrayUrl == "g.jpg");
            percents.Should().BeEquivalentTo(new Dictionary<string, double> { ["A"] = 12.5, ["B"] = 3.25 });
        }
    }
}
