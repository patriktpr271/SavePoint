using System.Security.Claims;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using SavePoint.BusinessLogic.Services;
using SavePoint.DAL.Contexts;
using SavePoint.Entities.Users;
using SavePoint.Host.Services.Email;

namespace SavePoint.Host.Configuration
{
    /// <summary>
    /// Account settings resolved at startup (section "Auth", plus "App:PublicUrl").
    /// </summary>
    public class AccountOptions
    {
        /// <summary>New accounts must confirm their email before signing in. Defaults to on when email is configured.</summary>
        public bool RequireConfirmedEmail { get; set; }

        /// <summary>The admin API and Hangfire need a sign-in with an authenticator code. Default on.</summary>
        public bool RequireAdminTwoFactor { get; set; } = true;

        /// <summary>The site's public address, used to build the links in emails (never taken from the request's Host header).</summary>
        public string PublicUrl { get; set; } = string.Empty;

        /// <summary>Reads and checks the settings. Throws if email is configured without a usable public URL.</summary>
        public static AccountOptions From(IConfiguration configuration)
        {
            var email = configuration.GetSection(EmailOptions.SectionName).Get<EmailOptions>() ?? new EmailOptions();
            var account = new AccountOptions
            {
                RequireConfirmedEmail = configuration.GetValue<bool?>("Auth:RequireConfirmedEmail") ?? email.IsConfigured,
                RequireAdminTwoFactor = configuration.GetValue("Auth:RequireAdminTwoFactor", true),
                PublicUrl = configuration["App:PublicUrl"] ?? string.Empty,
            };

            if ((email.IsConfigured || account.RequireConfirmedEmail) && !Uri.TryCreate(account.PublicUrl, UriKind.Absolute, out _))
            {
                throw new InvalidOperationException(
                    "App:PublicUrl must be the site's absolute address (e.g. https://savepoint.example.org) when email is " +
                    "configured or confirmation is required: it is used for the links in account emails.");
            }
            return account;
        }

        /// <summary>
        /// A link to a frontend page with the values after "#": the fragment never reaches the server,
        /// so tokens don't end up in Caddy's access log (which CrowdSec also reads).
        /// </summary>
        public string Link(string path, IDictionary<string, string> values)
        {
            var fragment = string.Join("&", values.Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value)}"));
            return $"{PublicUrl.TrimEnd('/')}{path}#{fragment}";
        }
    }

    public static class IdentityConfiguration
    {
        /// <summary>Policy for the admin API and dashboard: Admin role, and (by default) signed in with two-factor.</summary>
        public const string AdminPolicy = "Admin";

        /// <summary>The "amr" claim Identity adds to the sign-in cookie after a two-factor sign-in.</summary>
        public const string AmrClaim = "amr";
        public const string MfaValue = "mfa";

        public const string PasswordResetTokenProvider = "PasswordReset";

        public static IServiceCollection AddIdentityServices(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
        {
            // Everything that depends on settings is resolved lazily from the final configuration
            // (test hosts add their settings after Program has registered the services).
            services.AddSingleton(sp => AccountOptions.From(sp.GetRequiredService<IConfiguration>()));
            services.AddMemoryCache();
            services.AddOptions<EmailOptions>().BindConfiguration(EmailOptions.SectionName);
            services.AddTransient<IEmailSender<ApplicationUser>>(sp =>
                sp.GetRequiredService<IOptions<EmailOptions>>().Value.IsConfigured
                    ? ActivatorUtilities.CreateInstance<SmtpEmailSender>(sp)
                    : ActivatorUtilities.CreateInstance<LoggingEmailSender>(sp));

            services.AddIdentity<ApplicationUser, IdentityRole>(options =>
            {
                // Password settings
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequireUppercase = true;
                options.Password.RequiredLength = 8;
                options.Password.RequiredUniqueChars = 1;

                // Lockout settings (also covers wrong authenticator codes)
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.AllowedForNewUsers = true;

                // User settings
                options.User.AllowedUserNameCharacters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-._@+";
                options.User.RequireUniqueEmail = true;

                options.SignIn.RequireConfirmedPhoneNumber = false;

                options.Tokens.PasswordResetTokenProvider = PasswordResetTokenProvider;
            })
            .AddEntityFrameworkStores<ApplicationDbContext>()
            .AddDefaultTokenProviders()
            .AddTokenProvider<PasswordResetTokenProvider<ApplicationUser>>(PasswordResetTokenProvider);

            services.AddOptions<IdentityOptions>().Configure<AccountOptions>((options, account) =>
                options.SignIn.RequireConfirmedEmail = account.RequireConfirmedEmail);

            // Email confirmation links (default provider): 24 hours. Password reset links: 1 hour.
            services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromHours(24));
            services.Configure<PasswordResetTokenProviderOptions>(o =>
            {
                o.Name = PasswordResetTokenProvider;
                o.TokenLifespan = TimeSpan.FromHours(1);
            });

            // Re-check the sign-in cookie against the database every minute, so a suspended
            // account or removed admin role takes effect quickly instead of after 30 minutes.
            services.Configure<SecurityStampValidatorOptions>(options =>
            {
                options.ValidationInterval = TimeSpan.FromMinutes(1);
                // The refreshed cookie is built from the database and would lose the "signed in with
                // two-factor" mark, which the admin policy needs; carry it over.
                options.OnRefreshingPrincipal = context =>
                {
                    var amr = context.CurrentPrincipal?.FindAll(AmrClaim).ToList() ?? new List<Claim>();
                    if (context.NewPrincipal?.Identity is ClaimsIdentity identity)
                    {
                        foreach (var claim in amr.Where(c => !identity.HasClaim(AmrClaim, c.Value)))
                        {
                            identity.AddClaim(new Claim(AmrClaim, claim.Value));
                        }
                    }
                    return Task.CompletedTask;
                };
            });

            // Configure cookie authentication
            services.ConfigureApplicationCookie(options =>
            {
                // Cookie settings
                options.Cookie.HttpOnly = true;
                // Development and the test host run over plain HTTP. Everywhere else the cookie is
                // HTTPS-only, and the __Host- prefix makes browsers refuse it if it isn't Secure,
                // has a Domain, or isn't on "/", so no other *.duckdns.org site can set or overwrite it.
                if (environment.IsDevelopment() || environment.IsEnvironment("Test"))
                {
                    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
                }
                else
                {
                    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                    options.Cookie.Name = "__Host-SavePoint";
                    options.Cookie.Path = "/";
                }
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.ExpireTimeSpan = TimeSpan.FromDays(7);
                options.SlidingExpiration = true;

                // API-friendly responses
                options.Events.OnRedirectToLogin = context =>
                {
                    context.Response.StatusCode = 401;
                    return Task.CompletedTask;
                };

                options.Events.OnRedirectToAccessDenied = context =>
                {
                    context.Response.StatusCode = 403;
                    return Task.CompletedTask;
                };
            });

            // The short-lived cookie that holds the half-finished sign-in between password and code.
            services.Configure<Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationOptions>(
                IdentityConstants.TwoFactorUserIdScheme, options =>
                {
                    options.Cookie.HttpOnly = true;
                    options.Cookie.SameSite = SameSiteMode.Strict;
                    options.Cookie.SecurePolicy = environment.IsDevelopment() || environment.IsEnvironment("Test")
                        ? CookieSecurePolicy.SameAsRequest
                        : CookieSecurePolicy.Always;
                    options.ExpireTimeSpan = TimeSpan.FromMinutes(5);
                });

            services.AddAuthorization();
            services.AddOptions<Microsoft.AspNetCore.Authorization.AuthorizationOptions>().Configure<AccountOptions>((options, account) =>
            {
                options.AddPolicy(AdminPolicy, policy =>
                {
                    policy.RequireRole(AdminService.AdminRole);
                    if (account.RequireAdminTwoFactor)
                    {
                        policy.RequireClaim(AmrClaim, MfaValue);
                    }
                });
            });

            return services;
        }

        /// <summary>True when the current sign-in was completed with an authenticator or recovery code.</summary>
        public static bool SignedInWithTwoFactor(this ClaimsPrincipal user) => user.HasClaim(AmrClaim, MfaValue);
    }

    public class PasswordResetTokenProviderOptions : DataProtectionTokenProviderOptions { }

    /// <summary>Separate token provider so password reset links can expire sooner than confirmation links.</summary>
    public class PasswordResetTokenProvider<TUser> : DataProtectorTokenProvider<TUser> where TUser : class
    {
        public PasswordResetTokenProvider(
            IDataProtectionProvider dataProtectionProvider,
            IOptions<PasswordResetTokenProviderOptions> options,
            ILogger<DataProtectorTokenProvider<TUser>> logger)
            : base(dataProtectionProvider, options, logger) { }
    }
}
