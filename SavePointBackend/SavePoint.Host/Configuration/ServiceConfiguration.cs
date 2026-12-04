namespace SavePoint.Host.Configuration
{
    /// <summary>
    /// Main configuration class that orchestrates all service registrations
    /// </summary>
    public static class ServiceConfiguration
    {
        /// <summary>
        /// Registers all application services in the dependency injection container
        /// </summary>
        /// <param name="services">The service collection</param>
        /// <param name="configuration">The application configuration</param>
        /// <param name="environment">The hosting environment</param>
        /// <returns>The configured service collection</returns>
        public static IServiceCollection AddApplicationServices(
            this IServiceCollection services, 
            IConfiguration configuration, 
            IHostEnvironment environment)
        {
            // Core Web API services
            services.AddWebApiServices();

            // Database and Entity Framework
            services.AddDatabaseServices(configuration);

            // Identity and Authentication
            services.AddIdentityServices(environment);

            // CORS configuration
            services.AddCorsConfiguration(configuration, environment);

            // AutoMapper profiles
            services.AddMappingProfiles();

            // Repository layer
            services.AddRepositories();

            // Business service layer
            services.AddBusinessServices();

            // Optional AWS review sentiment (off unless configured)
            services.AddReviewSentiment(configuration);

            // Reverse proxy, data-protection keys, health checks, rate limits
            services.AddHostingServices(configuration);

            // External services (IGDB, etc.)
            services.AddExternalServices(configuration);

            // Hangfire background job processing (skipped in test environment)
            services.AddHangfireServices(configuration, environment);

            return services;
        }
    }

}