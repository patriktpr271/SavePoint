using System.Text.Json;
using SavePoint.Common.Dtos.Errors;

namespace SavePoint.Host.Middleware
{
    /// <summary>
    /// CSRF protection for the cookie-authenticated API: state-changing requests (POST, PUT, PATCH,
    /// DELETE under /api) must come from the app's own origin (or an allowed dev origin).
    ///
    /// SameSite=Lax alone is not enough here: every other site on *.homemig.duckdns.org counts as
    /// "same-site", so a page on one of them could send requests with the SavePoint cookie.
    /// Browsers send Origin on such requests and Sec-Fetch-Site on all of them; non-browser clients
    /// (curl, tests) send neither and are let through, since they have no victim cookie to abuse.
    /// </summary>
    public class CrossSiteRequestMiddleware
    {
        private static readonly HashSet<string> SafeMethods = new(StringComparer.OrdinalIgnoreCase)
        {
            HttpMethods.Get, HttpMethods.Head, HttpMethods.Options, HttpMethods.Trace,
        };

        private readonly RequestDelegate _next;
        private readonly HashSet<string> _allowedOrigins;
        private readonly ILogger<CrossSiteRequestMiddleware> _logger;

        public CrossSiteRequestMiddleware(RequestDelegate next, IEnumerable<string> allowedOrigins, ILogger<CrossSiteRequestMiddleware> logger)
        {
            _next = next;
            _allowedOrigins = new HashSet<string>(allowedOrigins.Select(o => o.TrimEnd('/')), StringComparer.OrdinalIgnoreCase);
            _logger = logger;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            var request = context.Request;
            if (SafeMethods.Contains(request.Method) || !request.Path.StartsWithSegments("/api") || IsAllowed(request))
            {
                await _next(context);
                return;
            }

            _logger.LogWarning("Blocked cross-site {Method} {Path} (Origin: {Origin}, Sec-Fetch-Site: {Site})",
                request.Method, request.Path, request.Headers.Origin.ToString(), request.Headers["Sec-Fetch-Site"].ToString());

            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            context.Response.ContentType = "application/json";
            var body = new ApiErrorResponse
            {
                Message = "Cross-site requests are not allowed.",
                ErrorCode = "CROSS_SITE_REQUEST",
                StatusCode = StatusCodes.Status403Forbidden,
                TraceId = context.TraceIdentifier,
            };
            await context.Response.WriteAsync(JsonSerializer.Serialize(body, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
            }));
        }

        private bool IsAllowed(HttpRequest request)
        {
            var origin = request.Headers.Origin.ToString();
            if (!string.IsNullOrEmpty(origin))
            {
                // Scheme and host as seen after the forwarded headers (Caddy terminates TLS).
                var ownOrigin = $"{request.Scheme}://{request.Host}";
                return string.Equals(origin, ownOrigin, StringComparison.OrdinalIgnoreCase)
                    || _allowedOrigins.Contains(origin);
            }

            var site = request.Headers["Sec-Fetch-Site"].ToString();
            return string.IsNullOrEmpty(site)
                || site.Equals("same-origin", StringComparison.OrdinalIgnoreCase)
                || site.Equals("none", StringComparison.OrdinalIgnoreCase);
        }
    }
}
