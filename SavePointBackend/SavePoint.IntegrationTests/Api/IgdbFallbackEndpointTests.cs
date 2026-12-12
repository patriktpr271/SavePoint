using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using SavePoint.BusinessLogic.Services.Interfaces;
using SavePoint.IntegrationTests.Fixtures;

namespace SavePoint.IntegrationTests.Api
{
    public class IgdbFallbackEndpointTests : IClassFixture<WebApplicationFixture>
    {
        private readonly WebApplicationFixture _factory;
        private readonly Mock<IIgdbFallbackService> _fallback = new();

        public IgdbFallbackEndpointTests(WebApplicationFixture factory)
        {
            _factory = factory;
        }

        private HttpClient NewClient(Dictionary<string, string?>? config = null) =>
            _factory.WithWebHostBuilder(b =>
            {
                if (config != null)
                    b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(config));
                b.ConfigureTestServices(s =>
                {
                    s.RemoveAll<IIgdbFallbackService>();
                    s.AddSingleton(_fallback.Object);
                });
            }).CreateClient();

        private void SearchReturns(IgdbFallbackStatus status, params IgdbSearchHit[] games) =>
            _fallback.Setup(f => f.SearchAsync(It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new IgdbSearchOutcome(status, games));

        private void ImportReturns(IgdbFallbackStatus status, Guid? id = null) =>
            _fallback.Setup(f => f.ImportAsync(It.IsAny<long>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new IgdbImportOutcome(status, id));

        [Fact]
        public async Task Search_Anonymous_ReturnsGames()
        {
            SearchReturns(IgdbFallbackStatus.Ok, new IgdbSearchHit(1022, "Clockwork Aquario", "https://images.igdb.com/x.jpg", 2021));

            var response = await NewClient().GetAsync("/api/game/igdb-search?q=clockwork");

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var game = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement[0];
            game.GetProperty("igdbId").GetInt64().Should().Be(1022);
            game.GetProperty("name").GetString().Should().Be("Clockwork Aquario");
            game.GetProperty("coverUrl").GetString().Should().Be("https://images.igdb.com/x.jpg");
            game.GetProperty("releaseYear").GetInt32().Should().Be(2021);
        }

        [Fact]
        public async Task Search_Anonymous_AsksWithoutAdultGames()
        {
            SearchReturns(IgdbFallbackStatus.Ok);

            await NewClient().GetAsync("/api/game/igdb-search?q=clockwork");

            _fallback.Verify(f => f.SearchAsync("clockwork", false, It.IsAny<CancellationToken>()));
        }

        [Theory]
        [InlineData("ab")]
        [InlineData("%20%20ab%20%20")]
        public async Task Search_TermTooShort_Returns400(string q)
        {
            SearchReturns(IgdbFallbackStatus.Ok);

            var response = await NewClient().GetAsync($"/api/game/igdb-search?q={q}");

            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await response.Content.ReadAsStringAsync()).Should().Contain("Search text must be 3 to 100 characters");
        }

        [Fact]
        public async Task Search_TermTooLong_Returns400()
        {
            SearchReturns(IgdbFallbackStatus.Ok);

            var response = await NewClient().GetAsync($"/api/game/igdb-search?q={new string('a', 101)}");

            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await response.Content.ReadAsStringAsync()).Should().Contain("Search text must be 3 to 100 characters");
        }

        [Fact]
        public async Task Search_Unavailable_Returns503()
        {
            SearchReturns(IgdbFallbackStatus.Unavailable);

            (await NewClient().GetAsync("/api/game/igdb-search?q=zelda")).StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        }

        [Fact]
        public async Task Search_Busy_Returns429()
        {
            SearchReturns(IgdbFallbackStatus.Busy);

            (await NewClient().GetAsync("/api/game/igdb-search?q=zelda")).StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        }

        [Fact]
        public async Task Import_Anonymous_ReturnsGameId()
        {
            var id = Guid.NewGuid();
            ImportReturns(IgdbFallbackStatus.Ok, id);

            var response = await NewClient().PostAsync("/api/game/igdb/1022/import", null);

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetGuid().Should().Be(id);
            _fallback.Verify(f => f.ImportAsync(1022, It.IsAny<CancellationToken>()));
        }

        [Fact]
        public async Task Import_NotFound_Returns404()
        {
            ImportReturns(IgdbFallbackStatus.NotFound);

            (await NewClient().PostAsync("/api/game/igdb/5/import", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        [Fact]
        public async Task Import_QuotaExceeded_Returns429()
        {
            ImportReturns(IgdbFallbackStatus.QuotaExceeded);

            (await NewClient().PostAsync("/api/game/igdb/5/import", null)).StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        }

        [Fact]
        public async Task Search_21stRequestInAMinuteFromOneClient_Returns429()
        {
            SearchReturns(IgdbFallbackStatus.Ok);
            var client = NewClient(new() { ["RateLimit:IgdbSearchesPerMinute"] = "20" });

            for (var i = 0; i < 20; i++)
                (await client.GetAsync($"/api/game/igdb-search?q=game{i}")).StatusCode.Should().Be(HttpStatusCode.OK);

            (await client.GetAsync("/api/game/igdb-search?q=one-more")).StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        }
    }
}
