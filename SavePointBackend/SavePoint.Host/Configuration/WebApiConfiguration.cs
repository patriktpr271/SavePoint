using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using SavePoint.Host.Middleware;
using SavePoint.Host.Filters;

namespace SavePoint.Host.Configuration
{
    public static class WebApiConfiguration
    {
        public static IServiceCollection AddWebApiServices(this IServiceCollection services)
        {
            // Add controllers with JSON configuration and filters
            services.AddControllers(options =>
            {
                // Add global model validation filter
                options.Filters.Add<ModelValidationFilter>();
            })
            .AddJsonOptions(options =>
            {
                options.JsonSerializerOptions.ReferenceHandler = ReferenceHandler.IgnoreCycles;
                options.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
            });

            // Disable automatic model validation since we handle it in the filter
            services.Configure<ApiBehaviorOptions>(options =>
            {
                options.SuppressModelStateInvalidFilter = true;
            });

            // Add API documentation
            services.AddEndpointsApiExplorer();
            services.AddSwaggerGen();

            return services;
        }

        public static WebApplication ConfigureWebApiPipeline(this WebApplication app)
        {
            // Read X-Forwarded-* from the local reverse proxy first, so everything after sees
            // the real client IP and scheme. TLS itself is handled by the proxy (Caddy).
            app.UseForwardedHeaders();

            // Global exception handling (should be one of the first middleware)
            app.UseGlobalExceptionHandling();

            if (app.Environment.IsDevelopment())
            {
                app.UseSwagger();
                app.UseSwaggerUI();
            }

            // Unauthenticated liveness + database check for container health checks.
            app.MapHealthChecks("/healthz");

            // CORS middleware (should be before authentication)
            app.UseCors("AllowFrontend");

            // CSRF: POST/PUT/PATCH/DELETE under /api only from our own origin (or allowed dev origins).
            app.UseCrossSiteRequestProtection(CorsConfiguration.GetAllowedOrigins(app.Configuration, app.Environment));

            // Outside development the built frontend is served from wwwroot by this app.
            if (!app.Environment.IsDevelopment())
            {
                app.UseDefaultFiles();
                app.UseStaticFiles();
            }

            // Authentication first: the per-user write limit and the output cache need to know who
            // is signed in (signed-in users never get cached responses).
            app.UseAuthentication();
            app.UseRateLimiter();
            app.UseOutputCache();
            app.UseAuthorization();

            // Hangfire dashboard (admin only; skipped automatically in the test environment)
            app.UseHangfireDashboard();

            app.MapControllers();

            // SPA routing: unknown non-API paths get index.html
            if (!app.Environment.IsDevelopment())
            {
                app.MapFallbackToFile("index.html");
            }

            return app;
        }
    }
}