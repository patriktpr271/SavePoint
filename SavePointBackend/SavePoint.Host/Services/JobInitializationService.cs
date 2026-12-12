using Hangfire;
using SavePoint.BusinessLogic.Services.Interfaces;

namespace SavePoint.Host.Services
{
    /// <summary>
    /// Background service that initializes Hangfire recurring jobs on application startup
    /// </summary>
    public class JobInitializationService : IHostedService
    {
        private readonly IServiceProvider _serviceProvider;
        private readonly ILogger<JobInitializationService> _logger;

        public JobInitializationService(IServiceProvider serviceProvider, ILogger<JobInitializationService> logger)
        {
            _serviceProvider = serviceProvider;
            _logger = logger;
        }

        public async Task StartAsync(CancellationToken cancellationToken)
        {
            _logger.LogInformation("Starting job initialization service...");

            try
            {
                // Use a scope to resolve scoped services
                using var scope = _serviceProvider.CreateScope();
                var backgroundJobService = scope.ServiceProvider.GetRequiredService<IBackgroundJobService>();
                
                // Initialize recurring jobs
                await backgroundJobService.SetupRecurringJobsAsync();

                // Hourly clean-up of unconfirmed accounts, only while confirmation is required.
                var recurringJobs = scope.ServiceProvider.GetRequiredService<Hangfire.IRecurringJobManager>();
                if (scope.ServiceProvider.GetRequiredService<SavePoint.Host.Configuration.AccountOptions>().RequireConfirmedEmail)
                {
                    recurringJobs.AddOrUpdate<AccountCleanupJob>(
                        AccountCleanupJob.RecurringJobId,
                        "default",
                        job => job.DeleteExpiredUnconfirmedAccountsAsync(),
                        Hangfire.Cron.Hourly(),
                        new Hangfire.RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });
                }
                else
                {
                    recurringJobs.RemoveIfExists(AccountCleanupJob.RecurringJobId);
                }

                // Hourly content check of lists not checked yet (old lists, or saved while the moderation API was down).
                recurringJobs.AddOrUpdate<SavePoint.BusinessLogic.Services.Moderation.ListModerationScanService>(
                    SavePoint.BusinessLogic.Services.Moderation.ListModerationScanService.RecurringJobId,
                    "default",
                    job => job.ScanAsync(),
                    Hangfire.Cron.Hourly(),
                    new Hangfire.RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });
                
                _logger.LogInformation("Recurring jobs initialized successfully");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to initialize recurring jobs");
                // Don't throw - let the application continue to start
            }
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            _logger.LogInformation("Job initialization service stopping...");
            return Task.CompletedTask;
        }
    }
}