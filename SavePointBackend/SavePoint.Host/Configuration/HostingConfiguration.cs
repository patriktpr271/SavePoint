using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using SavePoint.DAL.Contexts;

namespace SavePoint.Host.Configuration
{
    /// <summary>
    /// Settings for running behind a reverse proxy on a small server:
    /// forwarded headers, persistent data-protection keys, health checks and rate limits.
    /// </summary>
    public static class HostingConfiguration
    {
        public const string AuthRateLimitPolicy = "auth";
        public const string SearchRateLimitPolicy = "search";
        public const string IgdbSearchRateLimitPolicy = "igdb-search";
        public const string IgdbImportRateLimitPolicy = "igdb-import";

        /// <summary>Rate-limit partition for a client: its IPv4 address, or its IPv6 /64 network.</summary>
        public static string ClientKey(HttpContext http)
        {
            var ip = http.Connection.RemoteIpAddress;
            if (ip == null) return "unknown";
            if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
            if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6)
            {
                var bytes = ip.GetAddressBytes();
                Array.Clear(bytes, 8, 8);
                return new IPAddress(bytes) + "/64";
            }
            return ip.ToString();
        }

        public static IServiceCollection AddHostingServices(this IServiceCollection services, IConfiguration configuration)
        {
            // Trust X-Forwarded-* only from the reverse proxy, so links, redirects, "is this HTTPS?"
            // and per-IP rate limits use the real values, and visitors can't spoof them.
            // App:TrustedProxies: comma-separated IPs or CIDRs. Default: loopback only. In a Docker
            // bridge network, Caddy's requests arrive from the network gateway, so list that IP.
            var trusted = (configuration["App:TrustedProxies"] ?? "127.0.0.1,::1")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            services.Configure<ForwardedHeadersOptions>(options =>
            {
                options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
                options.KnownIPNetworks.Clear();
                options.KnownProxies.Clear();
                foreach (var entry in trusted)
                {
                    if (entry.Contains('/'))
                    {
                        // CIDR such as 172.18.0.0/16. A malformed range stops startup rather than
                        // being skipped, so a typo can't silently stop the real client IP from showing.
                        if (!System.Net.IPNetwork.TryParse(entry, out var network))
                            throw new InvalidOperationException($"App:TrustedProxies: '{entry}' is not a valid network (use the network address, e.g. 172.18.0.0/16).");
                        options.KnownIPNetworks.Add(network);
                    }
                    else if (IPAddress.TryParse(entry, out var ip))
                        options.KnownProxies.Add(ip);
                }
            });

            // Sign-in cookies are encrypted with data-protection keys. Keep them in the data folder
            // (App:DataPath, e.g. /data) so users stay signed in across restarts and image updates.
            var dataPath = configuration["App:DataPath"];
            var dataProtection = services.AddDataProtection().SetApplicationName("SavePoint");
            if (!string.IsNullOrWhiteSpace(dataPath))
            {
                dataProtection.PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(dataPath, "keys")));
            }

            services.AddHealthChecks().AddDbContextCheck<ApplicationDbContext>("database");

            // Rate limits, all per client (IPv4 address, or IPv6 /64: one home gets a whole /64).
            // Caddy limits too; these are the fallback and the per-user write limit.
            // Values are read when the limiter is built (first request), not at registration, so
            // configuration added later (e.g. by a test host) is respected.
            services.AddRateLimiter(options =>
            {
                var authPerMinute = configuration.GetValue("RateLimit:AuthPerMinute", 10);
                var perIpPerMinute = configuration.GetValue("RateLimit:PerIpPerMinute", 300);
                var perIpBurst = configuration.GetValue("RateLimit:PerIpBurst", 100);
                var writesPerUserPerMinute = configuration.GetValue("RateLimit:WritesPerUserPerMinute", 30);
                var searchConcurrency = configuration.GetValue("RateLimit:SearchConcurrency", 8);
                var igdbSearchesPerMinute = configuration.GetValue("RateLimit:IgdbSearchesPerMinute", 20);
                var igdbImportsPerMinute = configuration.GetValue("RateLimit:IgdbImportsPerMinute", 10);

                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

                // Every request: token bucket per client (bursts for page loads, steady rate after).
                var perIp = PartitionedRateLimiter.Create<HttpContext, string>(http =>
                    http.Request.Path.StartsWithSegments("/healthz")
                        ? RateLimitPartition.GetNoLimiter("healthz")
                        : RateLimitPartition.GetTokenBucketLimiter(ClientKey(http), _ => new TokenBucketRateLimiterOptions
                        {
                            TokenLimit = perIpBurst,
                            TokensPerPeriod = Math.Max(1, perIpPerMinute / 6),
                            ReplenishmentPeriod = TimeSpan.FromSeconds(10),
                            QueueLimit = 0,
                            AutoReplenishment = true,
                        }));

                // Signed-in writes (reviews, lists, votes): per account, whatever IP it comes from.
                var writesPerUser = PartitionedRateLimiter.Create<HttpContext, string>(http =>
                {
                    var userId = http.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
                    var isWrite = !HttpMethods.IsGet(http.Request.Method) && !HttpMethods.IsHead(http.Request.Method)
                        && !HttpMethods.IsOptions(http.Request.Method);
                    if (userId == null || !isWrite || !http.Request.Path.StartsWithSegments("/api"))
                        return RateLimitPartition.GetNoLimiter("none");

                    return RateLimitPartition.GetFixedWindowLimiter("user:" + userId, _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = writesPerUserPerMinute,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                    });
                });

                options.GlobalLimiter = PartitionedRateLimiter.CreateChained(perIp, writesPerUser);

                // Sign-in and sign-up: slow down password guessing and account spam.
                options.AddPolicy(AuthRateLimitPolicy, http =>
                    RateLimitPartition.GetFixedWindowLimiter(ClientKey(http), _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = authPerMinute,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                    }));

                // Game search with a text term is the most expensive query: cap how many run at once
                // (for everyone together); a few more wait briefly, the rest get 429.
                options.AddPolicy(SearchRateLimitPolicy, http =>
                    string.IsNullOrWhiteSpace(http.Request.Query["search"])
                        ? RateLimitPartition.GetNoLimiter("no-search")
                        : RateLimitPartition.GetConcurrencyLimiter("search", _ => new ConcurrencyLimiterOptions
                        {
                            PermitLimit = searchConcurrency,
                            QueueLimit = searchConcurrency * 2,
                            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                        }));

                // IGDB searches and imports for visitors: per client. The site-wide caps (calls at once,
                // imports a day) are in IgdbOnDemandGate.
                options.AddPolicy(IgdbSearchRateLimitPolicy, http =>
                    RateLimitPartition.GetFixedWindowLimiter(ClientKey(http), _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = igdbSearchesPerMinute,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                    }));
                options.AddPolicy(IgdbImportRateLimitPolicy, http =>
                    RateLimitPartition.GetFixedWindowLimiter(ClientKey(http), _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = igdbImportsPerMinute,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                    }));

                options.OnRejected = async (context, token) =>
                {
                    if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                    {
                        context.HttpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();
                    }
                    context.HttpContext.Response.ContentType = "application/json";
                    await context.HttpContext.Response.WriteAsync(
                        "{\"message\":\"Too many requests. Wait a minute, then try again.\"}", token);
                };
            });

            // Cache for anonymous GETs of public data (see OutputCachePolicies). Small: the
            // container has 640 MB in total.
            services.AddOutputCache(options =>
            {
                options.SizeLimit = configuration.GetValue("OutputCache:SizeLimitMb", 32L) * 1024 * 1024;
                options.AddPolicy(OutputCachePolicies.Lookups, b => b.Expire(TimeSpan.FromHours(1)));
                options.AddPolicy(OutputCachePolicies.Games, b => b.Expire(TimeSpan.FromMinutes(1)));
            });

            return services;
        }

        /// <summary>
        /// "SavePoint.Host healthcheck": calls /healthz on the local listen address and returns an
        /// exit code. Lets the container health check work in an image without a shell or curl.
        /// </summary>
        public static async Task<int> RunHealthCheckAsync()
        {
            var urls = Environment.GetEnvironmentVariable("ASPNETCORE_URLS") ?? "http://127.0.0.1:8080";
            var baseUrl = urls.Split(';', StringSplitOptions.RemoveEmptyEntries)[0]
                .Replace("://+", "://127.0.0.1").Replace("://*", "://127.0.0.1").Replace("://0.0.0.0", "://127.0.0.1");
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
                var response = await http.GetAsync($"{baseUrl.TrimEnd('/')}/healthz");
                return response.IsSuccessStatusCode ? 0 : 1;
            }
            catch
            {
                return 1;
            }
        }
    }

    /// <summary>
    /// Output-cache policy names. The default policy only caches anonymous GET/HEAD 200 responses
    /// that don't set cookies, and varies by the full query string.
    /// </summary>
    public static class OutputCachePolicies
    {
        /// <summary>Genres, platforms, companies: change only when an import runs.</summary>
        public const string Lookups = "lookups";
        /// <summary>Game lists, popular games, game details (short: details include the average user rating).</summary>
        public const string Games = "games";
    }
}
