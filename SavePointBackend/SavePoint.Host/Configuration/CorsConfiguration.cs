namespace SavePoint.Host.Configuration
{
    public static class CorsConfiguration
    {
        public static IServiceCollection AddCorsConfiguration(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
        {
            services.AddCors(options =>
            {
                options.AddPolicy("AllowFrontend", policy =>
                {
                    policy.WithOrigins(GetAllowedOrigins(configuration, environment))
                          .AllowAnyHeader()
                          .AllowAnyMethod()
                          .AllowCredentials();
                });
            });

            return services;
        }

        /// <summary>
        /// Origins other than the app's own that may call the API with the sign-in cookie.
        /// In production the app serves its own frontend (same origin), so none are needed.
        /// The Vite dev servers are allowed only in development. Extra: Cors:AllowedOrigins, comma-separated.
        /// </summary>
        public static string[] GetAllowedOrigins(IConfiguration configuration, IHostEnvironment environment)
        {
            var allowedOrigins = (configuration["Cors:AllowedOrigins"] ?? "")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();

            if (environment.IsDevelopment())
            {
                allowedOrigins.AddRange(new[]
                {
                    "http://localhost:5173",
                    "https://localhost:5173",
                    "https://localhost:7198",
                    "http://localhost:4173",
                    "https://localhost:4173",
                });
            }

            return allowedOrigins.ToArray();
        }
    }
}
