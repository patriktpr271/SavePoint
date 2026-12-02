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
                options.KnownNetworks.Clear();
                options.KnownProxies.Clear();
                foreach (var entry in trusted)
                {
                    var parts = entry.Split('/');
                    if (parts.Length == 2 && IPAddress.TryParse(parts[0], out var prefix) && int.TryParse(parts[1], out var length))
                        options.KnownNetworks.Add(new Microsoft.AspNetCore.HttpOverrides.IPNetwork(prefix, length));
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

            // Public sign-up: slow down password guessing and account spam, per client IP.
            var perMinute = configuration.GetValue("RateLimit:AuthPerMinute", 10);
            services.AddRateLimiter(options =>
            {
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.AddPolicy(AuthRateLimitPolicy, http =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                        _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = perMinute,
                            Window = TimeSpan.FromMinutes(1),
                            QueueLimit = 0,
                        }));
                options.OnRejected = async (context, token) =>
                {
                    context.HttpContext.Response.ContentType = "application/json";
                    await context.HttpContext.Response.WriteAsync(
                        "{\"message\":\"Too many attempts. Wait a minute, then try again.\"}", token);
                };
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
}
