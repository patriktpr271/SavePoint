using SavePoint.BusinessLogic.Services;
using SavePoint.BusinessLogic.Services.Interfaces;
using SavePoint.DAL.Repositories;
using SavePoint.DAL.Repositories.Interfaces;

namespace SavePoint.Host.Configuration
{
    public static class BusinessServicesConfiguration
    {
        public static IServiceCollection AddBusinessServices(this IServiceCollection services)
        {
            // Register business services
            services.AddScoped<IUserService, UserService>();
            services.AddScoped<IIGDBImportService, IGDBImportService>();
            services.AddScoped<IGameService, GameService>();
            services.AddScoped<ILookupService, LookupService>();
            services.AddScoped<IUserListService, UserListService>();
            services.AddScoped<IContentModerationService, SavePoint.BusinessLogic.Services.Moderation.ContentModerationService>();
            services.AddScoped<SavePoint.BusinessLogic.Services.Moderation.ListModerationScanService>();
            services.AddScoped<ISteamLibraryService, SteamLibraryService>();
            services.AddScoped<ISteamStoreImportService, SteamStoreImportService>();
            services.AddScoped<IPsnLibraryService, PsnLibraryService>();
            services.AddScoped<IReviewService, ReviewService>();
            services.AddScoped<IBackgroundJobService, BackgroundJobService>();
            services.AddScoped<SavePoint.Host.Services.AccountCleanupJob>();
            services.AddScoped<IAdminService, AdminService>();

            return services;
        }
    }
}