using System.Net;
using System.Text.Json;
using SavePoint.Common.Dtos.Lists;
using SavePoint.Entities.Games;
using SavePoint.IntegrationTests.Fixtures;

namespace SavePoint.IntegrationTests.Api
{
    /// <summary>
    /// Adult games are hidden from anonymous visitors and from signed-in users who didn't turn on "Show adult games";
    /// owners always see their own lists in full.
    /// </summary>
    public class AdultGameFilterTests : IClassFixture<WebApplicationFixture>
    {
        private const string Password = "Correct123";
        private readonly WebApplicationFixture _factory;

        public AdultGameFilterTests(WebApplicationFixture factory) => _factory = factory;

        private HttpClient NewClient() => _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });

        private static async Task SignInAsync(HttpClient client)
        {
            var name = "a" + Guid.NewGuid().ToString("N")[..10];
            var register = await client.PostAsJsonAsync("/api/auth/register", new RegisterDto
            {
                UserName = name, Email = $"{name}@example.com", Password = Password, DisplayName = "Test " + name,
            });
            register.StatusCode.Should().Be(HttpStatusCode.OK);
            var login = await client.PostAsJsonAsync("/api/auth/login", new LoginDto { EmailOrUsername = name, Password = Password });
            login.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        /// <summary>Adds a safe and an adult game whose names share a unique tag (the search term) and returns them.</summary>
        private async Task<(string Tag, Guid Safe, Guid Adult)> SeedAsync()
        {
            var tag = "Nsfwtag" + Guid.NewGuid().ToString("N")[..8];
            var safe = new Game { Id = Guid.NewGuid(), Name = tag + " Safe", ReleaseDate = DateTime.UtcNow, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
            var adult = new Game { Id = Guid.NewGuid(), Name = tag + " Adult", IsAdult = true, ReleaseDate = DateTime.UtcNow, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
            using var scope = _factory.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            context.Games.AddRange(safe, adult);
            await context.SaveChangesAsync();
            return (tag, safe.Id, adult.Id);
        }

        private static async Task<List<string>> SearchAsync(HttpClient client, string tag)
        {
            var response = await client.GetAsync($"/api/game?search={tag}");
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return doc.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("name").GetString()!).ToList();
        }

        private static Task<HttpResponseMessage> SetShowAdultAsync(HttpClient client, bool show, bool confirm) =>
            client.PutAsJsonAsync("/api/auth/me/content-settings", new ContentSettingsDto { ShowAdultGames = show, ConfirmAdult = confirm });

        [Fact]
        public async Task Anonymous_SearchHidesAdultGames()
        {
            var (tag, _, _) = await SeedAsync();

            (await SearchAsync(NewClient(), tag)).Should().Equal(tag + " Safe");
        }

        [Fact]
        public async Task Anonymous_AdultGamePage_IsForbidden_WithoutDetails()
        {
            var (tag, _, adult) = await SeedAsync();
            var client = NewClient();

            foreach (var url in new[] { $"/api/game/{adult}", $"/api/game/{adult}?showAdult=true" })
            {
                var response = await client.GetAsync(url);
                response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
                var body = await response.Content.ReadAsStringAsync();
                body.Should().Contain("ADULT_GAME_HIDDEN");
                body.Should().NotContain(tag);
            }
        }

        [Fact]
        public async Task SignedIn_Default_HidesAdultGames_ButCanOpenOneOnRequest()
        {
            var (tag, _, adult) = await SeedAsync();
            var client = NewClient();
            await SignInAsync(client);

            (await SearchAsync(client, tag)).Should().Equal(tag + " Safe");
            var page = await client.GetAsync($"/api/game/{adult}");
            page.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            using (var doc = JsonDocument.Parse(await page.Content.ReadAsStringAsync()))
                doc.RootElement.GetProperty("signedIn").GetBoolean().Should().BeTrue();

            var anyway = await client.GetAsync($"/api/game/{adult}?showAdult=true");
            anyway.StatusCode.Should().Be(HttpStatusCode.OK);
            (await anyway.Content.ReadFromJsonAsync<GameDetailDto>())!.IsAdult.Should().BeTrue();
        }

        [Fact]
        public async Task TurningOn_NeedsTheAgeConfirmation()
        {
            var client = NewClient();
            await SignInAsync(client);

            var response = await SetShowAdultAsync(client, show: true, confirm: false);

            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await response.Content.ReadAsStringAsync()).Should().Contain("ADULT_CONFIRMATION_REQUIRED");
        }

        [Fact]
        public async Task OptedIn_SeesAdultGames_AndCanTurnThemOffAgain()
        {
            var (tag, _, adult) = await SeedAsync();
            var client = NewClient();
            await SignInAsync(client);

            (await SetShowAdultAsync(client, show: true, confirm: true)).StatusCode.Should().Be(HttpStatusCode.OK);
            using (var me = JsonDocument.Parse(await client.GetStringAsync("/api/auth/me")))
                me.RootElement.GetProperty("showAdultGames").GetBoolean().Should().BeTrue();
            (await SearchAsync(client, tag)).Should().BeEquivalentTo(new[] { tag + " Safe", tag + " Adult" });
            (await client.GetAsync($"/api/game/{adult}")).StatusCode.Should().Be(HttpStatusCode.OK);

            (await SetShowAdultAsync(client, show: false, confirm: false)).StatusCode.Should().Be(HttpStatusCode.OK);
            (await SearchAsync(client, tag)).Should().Equal(tag + " Safe");
        }

        [Fact]
        public async Task OtherUsersList_HidesAdultGames_OwnerSeesAll()
        {
            var (_, safe, adult) = await SeedAsync();
            var owner = NewClient();
            await SignInAsync(owner);
            var created = await owner.PostAsJsonAsync("/api/list", new CreateUserListDto { Name = "Mixed games", IsPublic = true });
            created.StatusCode.Should().Be(HttpStatusCode.Created);
            var listId = (await created.Content.ReadFromJsonAsync<UserListDto>())!.Id;
            foreach (var gameId in new[] { safe, adult })
                (await owner.PostAsJsonAsync($"/api/list/{listId}/games", new AddGameToListDto { GameId = gameId }))
                    .IsSuccessStatusCode.Should().BeTrue();

            var asOwner = await owner.GetFromJsonAsync<UserListDto>($"/api/list/{listId}?includeGames=true");
            var asVisitor = await NewClient().GetFromJsonAsync<UserListDto>($"/api/list/{listId}?includeGames=true");

            asOwner!.Games!.Select(g => g.Id).Should().BeEquivalentTo(new[] { safe, adult });
            asOwner.HiddenAdultCount.Should().Be(0);
            asVisitor!.Games!.Select(g => g.Id).Should().Equal(safe);
            asVisitor.HiddenAdultCount.Should().Be(1);
        }
    }
}
