using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using SavePoint.IntegrationTests.Fixtures;
using System.Net;

namespace SavePoint.IntegrationTests.Api
{
    /// <summary>Test host with tiny rate limits, so the limits can be hit in a test.</summary>
    public class StrictLimitsFixture : WebApplicationFixture
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RateLimit:AuthPerMinute"] = "2",
                ["RateLimit:PerIpBurst"] = "5",
                ["RateLimit:PerIpPerMinute"] = "6",
            }));
        }
    }

    public class SecurityTests : IClassFixture<WebApplicationFixture>
    {
        private readonly HttpClient _client;

        public SecurityTests(WebApplicationFixture factory)
        {
            _client = factory.CreateClient();
        }

        private static HttpRequestMessage Login(string user, string password, string? origin = null, string? fetchSite = null)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
            {
                Content = JsonContent.Create(new LoginDto { EmailOrUsername = user, Password = password }),
            };
            if (origin != null) request.Headers.Add("Origin", origin);
            if (fetchSite != null) request.Headers.Add("Sec-Fetch-Site", fetchSite);
            return request;
        }

        [Theory]
        [InlineData("https://evil.example.com", null)]
        [InlineData("https://other.homemig.duckdns.org", null)]
        [InlineData(null, "same-site")]
        [InlineData(null, "cross-site")]
        public async Task StateChangingRequest_FromAnotherSite_IsForbidden(string? origin, string? fetchSite)
        {
            var response = await _client.SendAsync(Login("nobody", "Wrong123", origin, fetchSite));

            response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await response.Content.ReadAsStringAsync()).Should().Contain("CROSS_SITE_REQUEST");
        }

        [Theory]
        [InlineData("http://localhost", null)]
        [InlineData(null, "same-origin")]
        [InlineData(null, null)]
        public async Task StateChangingRequest_FromOwnOrigin_IsAllowed(string? origin, string? fetchSite)
        {
            var response = await _client.SendAsync(Login("nobody", "Wrong123", origin, fetchSite));

            // Reaches the login logic (unknown user), not the CSRF check.
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        [Fact]
        public async Task Login_AfterFiveWrongPasswords_IsLockedOut()
        {
            var name = "lock" + Guid.NewGuid().ToString("N")[..8];
            const string password = "Correct123";
            var register = await _client.PostAsJsonAsync("/api/auth/register", new RegisterDto
            {
                UserName = name, Email = $"{name}@example.com", Password = password, DisplayName = "Lock Test",
            });
            register.StatusCode.Should().Be(HttpStatusCode.OK);

            for (var i = 0; i < 5; i++)
            {
                await _client.SendAsync(Login(name, "Wrong12345"));
            }

            var response = await _client.SendAsync(Login(name, password));

            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await response.Content.ReadAsStringAsync()).Should().Contain("Too many failed sign-ins");
        }

        [Fact]
        public async Task GameSearch_WithOverlongTerm_IsRejected()
        {
            var response = await _client.GetAsync("/api/game?search=" + new string('a', 101));

            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        [Fact]
        public async Task PrivateListCheck_ForUnknownList_IsNotFound()
        {
            var response = await _client.GetAsync($"/api/List/{Guid.NewGuid()}/games/{Guid.NewGuid()}/check");

            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        [Fact]
        public async Task ReportList_SignedOut_IsUnauthorized()
        {
            var response = await _client.PostAsJsonAsync($"/api/List/{Guid.NewGuid()}/report", new { reason = "Spam" });

            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }
    }

    public class RateLimitTests : IClassFixture<StrictLimitsFixture>
    {
        private readonly HttpClient _client;

        public RateLimitTests(StrictLimitsFixture factory)
        {
            _client = factory.CreateClient();
        }

        [Fact]
        public async Task Requests_BeyondTheLimits_Get429()
        {
            // Sign-in limit: 2 per minute.
            var login = new LoginDto { EmailOrUsername = "nobody", Password = "Wrong123" };
            (await _client.PostAsJsonAsync("/api/auth/login", login)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await _client.PostAsJsonAsync("/api/auth/login", login)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await _client.PostAsJsonAsync("/api/auth/login", login)).StatusCode.Should().Be(HttpStatusCode.TooManyRequests);

            // General per-client limit: burst of 5 (3 used above), then 429.
            var statuses = new List<HttpStatusCode>();
            for (var i = 0; i < 4; i++)
            {
                statuses.Add((await _client.GetAsync("/api/lookup/genres")).StatusCode);
            }
            statuses.Should().Contain(HttpStatusCode.TooManyRequests);

            // The container health check is never limited.
            (await _client.GetAsync("/healthz")).StatusCode.Should().NotBe(HttpStatusCode.TooManyRequests);
        }
    }
}
