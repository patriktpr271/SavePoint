using System.Net;
using System.Text.Json;
using Hangfire;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using SavePoint.BusinessLogic.Services.Interfaces;
using SavePoint.Common.Dtos.Psn;
using SavePoint.IntegrationTests.Fixtures;

namespace SavePoint.IntegrationTests.Psn
{
    /// <summary>Hand-written PSN stand-in: knows one player, "RealPlayer".</summary>
    public class FakePsnClient : IPsnClient
    {
        public bool Available => true;

        public Task<PsnResult<PsnProfile>> FindProfileAsync(string onlineId, CancellationToken ct = default) =>
            Task.FromResult(onlineId == "RealPlayer"
                ? new PsnResult<PsnProfile>(PsnStatus.Ok, new PsnProfile("acc-1", "RealPlayer", null))
                : new PsnResult<PsnProfile>(PsnStatus.NotFound, null));

        public Task<PsnResult<PsnTrophySummary>> GetTrophySummaryAsync(string accountId, CancellationToken ct = default) =>
            Task.FromResult(new PsnResult<PsnTrophySummary>(PsnStatus.Ok,
                new PsnTrophySummary(10, 20, 1, new PsnTrophyCounts(1, 2, 3, 4))));

        public Task<PsnResult<IReadOnlyList<PsnTrophyTitle>>> GetTrophyTitlesAsync(string accountId, CancellationToken ct = default) =>
            Task.FromResult(new PsnResult<IReadOnlyList<PsnTrophyTitle>>(PsnStatus.Ok, new List<PsnTrophyTitle>()));

        public Task<PsnResult<IReadOnlyList<PsnPlayedTitle>>> GetPlayedTitlesAsync(string accountId, CancellationToken ct = default) =>
            Task.FromResult(new PsnResult<IReadOnlyList<PsnPlayedTitle>>(PsnStatus.Ok, new List<PsnPlayedTitle>()));

        public Task<PsnResult<IReadOnlyDictionary<string, string>>> GetTrophyListIdsAsync(string accountId, IReadOnlyCollection<string> titleIds, CancellationToken ct = default) =>
            Task.FromResult(new PsnResult<IReadOnlyDictionary<string, string>>(PsnStatus.Ok, new Dictionary<string, string>()));

        public Task<PsnResult<IReadOnlyList<PsnTrophy>>> GetTitleTrophiesAsync(string accountId, string npCommunicationId, string npServiceName, CancellationToken ct = default) =>
            Task.FromResult(new PsnResult<IReadOnlyList<PsnTrophy>>(PsnStatus.Ok, new List<PsnTrophy>()));
    }

    public class PsnControllerTests : IClassFixture<WebApplicationFixture>
    {
        private const string FakeNpsso = "FAKE-NPSSO-do-not-leak-0123456789";
        private const string Password = "Correct123";
        private readonly WebApplicationFixture _factory;

        public PsnControllerTests(WebApplicationFixture factory)
        {
            _factory = factory;
        }

        private HttpClient NewClient() =>
            _factory.WithWebHostBuilder(b =>
            {
                b.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Psn:Npsso"] = FakeNpsso,
                }));
                b.ConfigureTestServices(s =>
                {
                    s.RemoveAll<IPsnClient>();
                    s.AddSingleton<IPsnClient>(new FakePsnClient());
                    s.AddSingleton(Mock.Of<IBackgroundJobClient>());
                    s.RemoveAll<IIGDBImportService>();
                    s.AddSingleton(Mock.Of<IIGDBImportService>());
                });
            }).CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });

        private static async Task SignInAsync(HttpClient client)
        {
            var name = "p" + Guid.NewGuid().ToString("N")[..10];
            var register = await client.PostAsJsonAsync("/api/auth/register", new RegisterDto
            {
                UserName = name, Email = $"{name}@example.com", Password = Password, DisplayName = "Test " + name,
            });
            register.StatusCode.Should().Be(HttpStatusCode.OK);
            var login = await client.PostAsJsonAsync("/api/auth/login", new LoginDto { EmailOrUsername = name, Password = Password });
            login.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        private static StringContent Body(string onlineId) =>
            new(JsonSerializer.Serialize(new { onlineId }), System.Text.Encoding.UTF8, "application/json");

        [Fact]
        public async Task Status_Anonymous_IsUnauthorized()
        {
            var client = NewClient();

            var response = await client.GetAsync("/api/psn");

            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        [Fact]
        public async Task Link_UnknownName_ReturnsNotFound()
        {
            var client = NewClient();
            await SignInAsync(client);

            var response = await client.PostAsync("/api/psn/link", Body("NobodyHere"));

            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await response.Content.ReadAsStringAsync()).Should().Contain("No PlayStation account with that name.");
        }

        [Fact]
        public async Task Link_KnownName_IsLinked_AndNeverExposesTheToken()
        {
            var client = NewClient();
            await SignInAsync(client);

            var link = await client.PostAsync("/api/psn/link", Body("RealPlayer"));
            var status = await client.GetAsync("/api/psn");
            var library = await client.GetAsync("/api/psn/library");

            link.StatusCode.Should().Be(HttpStatusCode.OK);
            status.StatusCode.Should().Be(HttpStatusCode.OK);
            var statusBody = await status.Content.ReadAsStringAsync();
            using (var doc = JsonDocument.Parse(statusBody))
            {
                doc.RootElement.GetProperty("linked").GetBoolean().Should().BeTrue();
                doc.RootElement.GetProperty("onlineId").GetString().Should().Be("RealPlayer");
            }
            foreach (var body in new[] { await link.Content.ReadAsStringAsync(), statusBody, await library.Content.ReadAsStringAsync() })
                body.Should().NotContain(FakeNpsso);
        }

        [Fact]
        public async Task Unlink_ClearsTheLink()
        {
            var client = NewClient();
            await SignInAsync(client);
            (await client.PostAsync("/api/psn/link", Body("RealPlayer"))).StatusCode.Should().Be(HttpStatusCode.OK);

            var delete = await client.DeleteAsync("/api/psn/link");
            var status = await client.GetAsync("/api/psn");

            delete.StatusCode.Should().Be(HttpStatusCode.NoContent);
            using var doc = JsonDocument.Parse(await status.Content.ReadAsStringAsync());
            doc.RootElement.GetProperty("linked").GetBoolean().Should().BeFalse();
        }

        [Fact]
        public async Task Import_Unlinked_IsRateLimited429()
        {
            var client = NewClient();
            await SignInAsync(client);

            var response = await client.PostAsync("/api/psn/import", null);

            response.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
            (await response.Content.ReadAsStringAsync()).Should().Contain("You can refresh once every 10 minutes.");
        }
    }
}
