using IGDB;
using SavePoint.Host.Services.Psn;
using SavePoint.Host.Services.Steam;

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

            // Steam: "Sign in through Steam" needs nothing; library import needs a Web API key (Steam:ApiKey).
            services.AddSingleton(new SteamOptions { ApiKey = configuration["Steam:ApiKey"] ?? string.Empty });
            services.AddHttpClient<SteamClient>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(15);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("SavePoint");
            });
            services.AddTransient<SavePoint.BusinessLogic.Services.Interfaces.ISteamStoreClient>(sp => sp.GetRequiredService<SteamClient>());
            services.AddTransient<SavePoint.BusinessLogic.Services.Interfaces.ISteamStatsClient>(sp => sp.GetRequiredService<SteamClient>());

            // PlayStation: library import needs the NPSSO cookie of SavePoint's own PSN account (Psn:Npsso). Secret.
            services.AddSingleton(new PsnOptions { Npsso = configuration["Psn:Npsso"] ?? string.Empty });
            services.AddSingleton<PsnTokenStore>();
            services.AddHttpClient<PsnClient>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(15);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("SavePoint");
            }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
            services.AddTransient<SavePoint.BusinessLogic.Services.Interfaces.IPsnClient>(sp => sp.GetRequiredService<PsnClient>());

            return services;
        }
    }
}