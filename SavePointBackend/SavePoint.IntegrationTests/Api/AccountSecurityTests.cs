using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using SavePoint.Common.Dtos.Admin;
using SavePoint.Host.Services;
using SavePoint.IntegrationTests.Fixtures;

namespace SavePoint.IntegrationTests.Api
{
    /// <summary>Remembers the emails the app would have sent.</summary>
    public class CapturingEmailSender : IEmailSender<ApplicationUser>
    {
        public List<(string To, string Kind, string Link)> Sent { get; } = new();

        public Task SendConfirmationLinkAsync(ApplicationUser user, string email, string confirmationLink)
        {
            lock (Sent) Sent.Add((email, "confirm", confirmationLink));
            return Task.CompletedTask;
        }

        public Task SendPasswordResetLinkAsync(ApplicationUser user, string email, string resetLink)
        {
            lock (Sent) Sent.Add((email, "reset", resetLink));
            return Task.CompletedTask;
        }

        public Task SendPasswordResetCodeAsync(ApplicationUser user, string email, string resetCode) => Task.CompletedTask;

        public string LastLink(string to, string kind)
        {
            lock (Sent) return Sent.Last(e => e.To == to && e.Kind == kind).Link;
        }

        public int Count(string to, string kind)
        {
            lock (Sent) return Sent.Count(e => e.To == to && e.Kind == kind);
        }
    }

    /// <summary>
    /// Test host as production will run: confirmation required, admin area needs two-factor, and the sign-in
    /// cookie is re-checked against the database on every request (to prove the two-factor mark survives that).
    /// </summary>
    public class AccountSecurityFixture : WebApplicationFixture
    {
        public CapturingEmailSender Emails { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Auth:RequireConfirmedEmail"] = "true",
                ["Auth:RequireAdminTwoFactor"] = "true",
                ["App:PublicUrl"] = "https://savepoint.test",
            }));
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IEmailSender<ApplicationUser>>(Emails);
                services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.Zero);
            });
        }
    }

    public class AccountSecurityTests : IClassFixture<AccountSecurityFixture>
    {
        private const string Password = "Correct123";
        private readonly AccountSecurityFixture _factory;

        public AccountSecurityTests(AccountSecurityFixture factory)
        {
            _factory = factory;
        }

        private HttpClient NewClient() => _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });

        private static string NewName() => "u" + Guid.NewGuid().ToString("N")[..10];

        private static Dictionary<string, string> Fragment(string link)
        {
            link.Should().StartWith("https://savepoint.test/");
            link.Should().NotContain("?", "tokens must not be sent to the server in the query string");
            return link[(link.IndexOf('#') + 1)..].Split('&')
                .Select(p => p.Split('=', 2))
                .ToDictionary(p => Uri.UnescapeDataString(p[0]), p => Uri.UnescapeDataString(p[1]));
        }

        private static async Task<JsonElement> Json(HttpResponseMessage response) =>
            JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

        private static Task<HttpResponseMessage> Login(HttpClient client, string name, string password = Password) =>
            client.PostAsJsonAsync("/api/auth/login", new LoginDto { EmailOrUsername = name, Password = password });

        private async Task<string> RegisterAsync(HttpClient client, string name)
        {
            var response = await client.PostAsJsonAsync("/api/auth/register", new RegisterDto
            {
                UserName = name, Email = $"{name}@example.com", Password = Password, DisplayName = "Test " + name,
            });
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            (await Json(response)).GetProperty("confirmationRequired").GetBoolean().Should().BeTrue();
            return $"{name}@example.com";
        }

        private async Task<string> RegisterConfirmedAsync(HttpClient client, string name)
        {
            var email = await RegisterAsync(client, name);
            var values = Fragment(_factory.Emails.LastLink(email, "confirm"));
            var confirm = await client.PostAsJsonAsync("/api/auth/confirm-email", new ConfirmEmailDto { UserId = values["uid"], Code = values["code"] });
            confirm.StatusCode.Should().Be(HttpStatusCode.OK);
            return email;
        }

        // ---- Email confirmation ------------------------------------------------------------------

        [Fact]
        public async Task SignUp_RequiresConfirmation_ThenSignInWorks()
        {
            var client = NewClient();
            var name = NewName();
            var email = await RegisterAsync(client, name);

            var before = await Login(client, name);
            before.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await Json(before)).GetProperty("emailNotConfirmed").GetBoolean().Should().BeTrue();

            var link = _factory.Emails.LastLink(email, "confirm");
            link.Should().StartWith("https://savepoint.test/confirm-email#");
            var values = Fragment(link);
            (await client.PostAsJsonAsync("/api/auth/confirm-email", new ConfirmEmailDto { UserId = values["uid"], Code = values["code"] }))
                .StatusCode.Should().Be(HttpStatusCode.OK);

            (await Login(client, name)).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        [Fact]
        public async Task UnconfirmedAccount_WithWrongPassword_GetsTheGenericError()
        {
            var client = NewClient();
            var name = NewName();
            await RegisterAsync(client, name);

            var response = await Login(client, name, "Wrong1234");

            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var body = await Json(response);
            body.TryGetProperty("emailNotConfirmed", out _).Should().BeFalse("only someone who knows the password learns the account is unconfirmed");
        }

        [Fact]
        public async Task ConfirmEmail_WithTamperedCode_IsRejected()
        {
            var client = NewClient();
            var email = await RegisterAsync(client, NewName());
            var values = Fragment(_factory.Emails.LastLink(email, "confirm"));

            var response = await client.PostAsJsonAsync("/api/auth/confirm-email", new ConfirmEmailDto { UserId = values["uid"], Code = values["code"][..^4] + "AAAA" });

            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        [Fact]
        public async Task ResendConfirmation_AnswersTheSameForUnknownAddresses_AndHasACooldown()
        {
            var client = NewClient();
            var email = await RegisterAsync(client, NewName());

            var unknown = await client.PostAsJsonAsync("/api/auth/resend-confirmation", new EmailOnlyDto { Email = "nobody-" + email });
            var known = await client.PostAsJsonAsync("/api/auth/resend-confirmation", new EmailOnlyDto { Email = email });

            unknown.StatusCode.Should().Be(HttpStatusCode.OK);
            known.StatusCode.Should().Be(HttpStatusCode.OK);
            (await unknown.Content.ReadAsStringAsync()).Should().Be(await known.Content.ReadAsStringAsync());
            // The sign-up email started the cooldown, so the resend right after it sent nothing.
            _factory.Emails.Count(email, "confirm").Should().Be(1);
        }

        // ---- Password reset ----------------------------------------------------------------------

        [Fact]
        public async Task ForgotPassword_LinkSetsNewPassword_AndCanOnlyBeUsedOnce()
        {
            var client = NewClient();
            var name = NewName();
            var email = await RegisterConfirmedAsync(client, name);

            (await client.PostAsJsonAsync("/api/auth/forgot-password", new EmailOnlyDto { Email = email })).StatusCode.Should().Be(HttpStatusCode.OK);
            var link = _factory.Emails.LastLink(email, "reset");
            link.Should().StartWith("https://savepoint.test/reset-password#");
            var values = Fragment(link);

            var reset = await client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordDto { UserId = values["uid"], Code = values["code"], NewPassword = "Brandnew456" });
            reset.StatusCode.Should().Be(HttpStatusCode.OK);

            (await Login(client, name)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await Login(client, name, "Brandnew456")).StatusCode.Should().Be(HttpStatusCode.OK);

            // The token is tied to the old security stamp, so it doesn't work a second time.
            var again = await client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordDto { UserId = values["uid"], Code = values["code"], NewPassword = "Another789" });
            again.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        [Fact]
        public async Task ForgotPassword_ForUnconfirmedAccount_SendsNothing()
        {
            var client = NewClient();
            var email = await RegisterAsync(client, NewName());

            (await client.PostAsJsonAsync("/api/auth/forgot-password", new EmailOnlyDto { Email = email })).StatusCode.Should().Be(HttpStatusCode.OK);

            _factory.Emails.Count(email, "reset").Should().Be(0);
        }

        // ---- Two-factor --------------------------------------------------------------------------

        private static async Task<(string Key, List<string> RecoveryCodes)> EnableTwoFactorAsync(HttpClient client)
        {
            var setup = await client.PostAsync("/api/auth/2fa/authenticator", null);
            setup.StatusCode.Should().Be(HttpStatusCode.OK);
            var setupBody = await Json(setup);
            var key = setupBody.GetProperty("sharedKey").GetString()!.Replace(" ", "").ToUpperInvariant();
            setupBody.GetProperty("authenticatorUri").GetString().Should().StartWith("otpauth://totp/SavePoint%3A");

            var enable = await client.PostAsJsonAsync("/api/auth/2fa/enable", new AuthenticatorCodeDto { Code = Totp.Code(key) });
            enable.StatusCode.Should().Be(HttpStatusCode.OK);
            var codes = (await Json(enable)).GetProperty("recoveryCodes").EnumerateArray().Select(c => c.GetString()!).ToList();
            codes.Should().HaveCount(10);
            return (key, codes);
        }

        [Fact]
        public async Task TwoFactor_OnceEnabled_SignInNeedsTheCode()
        {
            var client = NewClient();
            var name = NewName();
            await RegisterConfirmedAsync(client, name);
            (await Login(client, name)).StatusCode.Should().Be(HttpStatusCode.OK);
            var (key, _) = await EnableTwoFactorAsync(client);
            (await client.PostAsync("/api/auth/logout", null)).StatusCode.Should().Be(HttpStatusCode.OK);

            var first = await Login(client, name);
            first.StatusCode.Should().Be(HttpStatusCode.OK);
            (await Json(first)).GetProperty("requiresTwoFactor").GetBoolean().Should().BeTrue();
            (await client.GetAsync("/api/auth/me")).StatusCode.Should().Be(HttpStatusCode.Unauthorized, "the password alone doesn't sign in");

            var wrong = await client.PostAsJsonAsync("/api/auth/login-2fa", new TwoFactorLoginDto { Code = "000000" });
            wrong.StatusCode.Should().Be(HttpStatusCode.BadRequest);

            var second = await client.PostAsJsonAsync("/api/auth/login-2fa", new TwoFactorLoginDto { Code = Totp.Code(key) });
            second.StatusCode.Should().Be(HttpStatusCode.OK);

            var me = await Json(await client.GetAsync("/api/auth/me"));
            me.GetProperty("twoFactorEnabled").GetBoolean().Should().BeTrue();
            me.GetProperty("signedInWithTwoFactor").GetBoolean().Should().BeTrue();
        }

        [Fact]
        public async Task TwoFactor_RecoveryCode_WorksOnce()
        {
            var client = NewClient();
            var name = NewName();
            await RegisterConfirmedAsync(client, name);
            await Login(client, name);
            var (_, codes) = await EnableTwoFactorAsync(client);
            await client.PostAsync("/api/auth/logout", null);

            await Login(client, name);
            var used = await client.PostAsJsonAsync("/api/auth/login-2fa", new TwoFactorLoginDto { Code = codes[0].ToLowerInvariant(), IsRecoveryCode = true });
            used.StatusCode.Should().Be(HttpStatusCode.OK);
            await client.PostAsync("/api/auth/logout", null);

            await Login(client, name);
            var reused = await client.PostAsJsonAsync("/api/auth/login-2fa", new TwoFactorLoginDto { Code = codes[0], IsRecoveryCode = true });
            reused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        // ---- Admin area --------------------------------------------------------------------------

        private async Task MakeAdminAsync(string name)
        {
            using var scope = _factory.Services.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            if (!await roles.RoleExistsAsync("Admin")) await roles.CreateAsync(new IdentityRole("Admin"));
            var user = await users.FindByNameAsync(name);
            await users.AddToRoleAsync(user!, "Admin");
        }

        [Fact]
        public async Task AdminArea_NeedsATwoFactorSignIn_AndKeepsItAcrossCookieRefreshes()
        {
            var client = NewClient();
            var name = NewName();
            await RegisterConfirmedAsync(client, name);
            await MakeAdminAsync(name);
            await Login(client, name);

            (await client.GetAsync("/api/admin/overview")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await Json(await client.GetAsync("/api/auth/me"))).GetProperty("adminNeedsTwoFactor").GetBoolean().Should().BeTrue();

            await EnableTwoFactorAsync(client); // this session now counts as a two-factor sign-in

            // ValidationInterval is zero here, so every request rebuilds the cookie from the database.
            // (The audit endpoint, not the overview: the overview's suspended-count query needs PostgreSQL.)
            (await client.GetAsync("/api/admin/audit")).StatusCode.Should().Be(HttpStatusCode.OK);
            (await client.GetAsync("/api/admin/audit")).StatusCode.Should().Be(HttpStatusCode.OK);

            var disable = await client.PostAsJsonAsync("/api/auth/2fa/disable", new AuthenticatorCodeDto { Code = "000000" });
            disable.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await disable.Content.ReadAsStringAsync()).Should().Contain("Admin accounts must keep");
        }

        [Fact]
        public async Task AdminActions_AreWrittenToTheAuditLog()
        {
            var admin = NewClient();
            var adminName = NewName();
            await RegisterConfirmedAsync(admin, adminName);
            await MakeAdminAsync(adminName);
            await Login(admin, adminName);
            await EnableTwoFactorAsync(admin);

            var targetName = NewName();
            await RegisterConfirmedAsync(NewClient(), targetName);
            string targetId;
            using (var scope = _factory.Services.CreateScope())
            {
                targetId = (await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByNameAsync(targetName))!.Id;
            }

            (await admin.PostAsync($"/api/admin/users/{targetId}/suspend", null)).StatusCode.Should().Be(HttpStatusCode.OK);
            (await admin.PostAsync($"/api/admin/users/{targetId}/restore", null)).StatusCode.Should().Be(HttpStatusCode.OK);

            var audit = await admin.GetFromJsonAsync<AdminAuditPageDto>("/api/admin/audit?pageSize=100");
            var mine = audit!.Items.Where(a => a.TargetUserName == targetName).ToList();
            mine.Select(a => a.Action).Should().Equal("Restore", "Suspend");
            mine.Should().OnlyContain(a => a.ActorUserName == adminName);
        }

        // ---- Clean-up job ------------------------------------------------------------------------

        [Fact]
        public async Task CleanupJob_DeletesOnlyOldUnconfirmedAccounts()
        {
            var client = NewClient();
            var oldUnconfirmed = NewName();
            var oldConfirmed = NewName();
            var newUnconfirmed = NewName();
            await RegisterAsync(client, oldUnconfirmed);
            await RegisterConfirmedAsync(client, oldConfirmed);
            await RegisterAsync(client, newUnconfirmed);

            using var scope = _factory.Services.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            foreach (var name in new[] { oldUnconfirmed, oldConfirmed })
            {
                var user = await users.FindByNameAsync(name);
                user!.CreatedAt = DateTime.UtcNow.AddDays(-3);
                await users.UpdateAsync(user);
            }

            await scope.ServiceProvider.GetRequiredService<AccountCleanupJob>().DeleteExpiredUnconfirmedAccountsAsync();

            (await users.FindByNameAsync(oldUnconfirmed)).Should().BeNull();
            (await users.FindByNameAsync(oldConfirmed)).Should().NotBeNull();
            (await users.FindByNameAsync(newUnconfirmed)).Should().NotBeNull();
        }

        [Fact]
        public async Task CleanupJob_DeletesAccountThatReportedAndVotedOnAList()
        {
            // Possible when confirmation was switched on after this account signed in and used the site.
            var client = NewClient();
            var ownerName = NewName();
            var reporterName = NewName();
            await RegisterConfirmedAsync(client, ownerName);
            await RegisterAsync(client, reporterName);

            using var scope = _factory.Services.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var owner = await users.FindByNameAsync(ownerName);
            var reporter = await users.FindByNameAsync(reporterName);
            var list = new SavePoint.Entities.Lists.UserList { Id = Guid.NewGuid(), Name = "Reported", UserId = owner!.Id };
            context.UserLists.Add(list);
            context.ListReports.Add(new SavePoint.Entities.Lists.ListReport { Id = Guid.NewGuid(), UserListId = list.Id, ReporterUserId = reporter!.Id, Reason = "Spam" });
            context.UserListVotes.Add(new SavePoint.Entities.Lists.UserListVote { Id = Guid.NewGuid(), UserListId = list.Id, UserId = reporter.Id, IsUpvote = false });
            await context.SaveChangesAsync();
            reporter.CreatedAt = DateTime.UtcNow.AddDays(-30);
            await users.UpdateAsync(reporter);
            context.ChangeTracker.Clear(); // the job runs in its own scope, with nothing tracked

            await scope.ServiceProvider.GetRequiredService<AccountCleanupJob>().DeleteExpiredUnconfirmedAccountsAsync();

            (await users.FindByNameAsync(reporterName)).Should().BeNull();
            (await context.ListReports.AnyAsync(r => r.UserListId == list.Id)).Should().BeFalse();
        }
    }

    /// <summary>RFC 6238 code generator, the same thing an authenticator app does.</summary>
    internal static class Totp
    {
        public static string Code(string base32Key)
        {
            var key = Base32Decode(base32Key);
            var counter = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30;
            var data = BitConverter.GetBytes(counter);
            if (BitConverter.IsLittleEndian) Array.Reverse(data);
            var hash = HMACSHA1.HashData(key, data);
            var offset = hash[^1] & 0x0f;
            var binary = ((hash[offset] & 0x7f) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
            return (binary % 1_000_000).ToString("D6");
        }

        private static byte[] Base32Decode(string input)
        {
            const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
            input = Regex.Replace(input.ToUpperInvariant(), "[^A-Z2-7]", "");
            var output = new List<byte>();
            int buffer = 0, bits = 0;
            foreach (var c in input)
            {
                buffer = (buffer << 5) | alphabet.IndexOf(c);
                bits += 5;
                if (bits >= 8)
                {
                    output.Add((byte)(buffer >> (bits - 8)));
                    bits -= 8;
                }
            }
            return output.ToArray();
        }
    }
}
