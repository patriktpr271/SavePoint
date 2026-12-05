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
            var (client, _) = Create("""{"response":{"game_count":2,"games":[{"appid":730,"playtime_forever":5},{"appid":570}]}}""");

            (await client.GetOwnedAppIdsAsync(SteamId)).Should().Equal(730, 570);
        }

        [Fact]
        public async Task OwnedGames_PrivateLibrary_ReturnsNull()
        {
            var (client, _) = Create("""{"response":{}}""");

            (await client.GetOwnedAppIdsAsync(SteamId)).Should().BeNull();
        }

        [Fact]
        public async Task OwnedGames_NoApiKey_Throws()
        {
            var (client, _) = Create("{}", apiKey: "");

            var act = () => client.GetOwnedAppIdsAsync(SteamId);
            await act.Should().ThrowAsync<SteamUnavailableException>();
        }
    }
}
