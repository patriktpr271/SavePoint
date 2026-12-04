using IGDB;

namespace SavePoint.Host.Configuration
{
    public static class ExternalServicesConfiguration
    {
        public static IServiceCollection AddExternalServices(this IServiceCollection services, IConfiguration configuration)
        {
            // Register IGDB Client using configuration values
            services.AddSingleton<IGDBClient>(sp =>
            {
                var clientId = configuration["IGDB:ClientId"] 
                    ?? throw new InvalidOperationException("IGDB:ClientId is not configured");
                // The IGDB client takes the Twitch client secret and fetches its own access tokens.
                // IGDB:AccessToken is the old name of the same setting.
                var clientSecret = configuration["IGDB:ClientSecret"];
                if (string.IsNullOrWhiteSpace(clientSecret))
                    clientSecret = configuration["IGDB:AccessToken"];
                clientSecret = clientSecret
                    ?? throw new InvalidOperationException("IGDB:ClientSecret is not configured");

                return new IGDBClient(clientId, clientSecret);
            });

            return services;
        }
    }
}