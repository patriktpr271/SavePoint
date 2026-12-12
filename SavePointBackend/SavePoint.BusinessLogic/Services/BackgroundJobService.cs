using Hangfire;
using Microsoft.Extensions.Logging;
using SavePoint.BusinessLogic.Services.Interfaces;
using SavePoint.DAL.Repositories.Interfaces;
using SavePoint.Entities.Jobs;
using System.Text.Json;
using System.ComponentModel;

namespace SavePoint.BusinessLogic.Services
{
    /// <summary>
    /// Service for managing background import jobs using Hangfire
    /// </summary>
    public class BackgroundJobService : IBackgroundJobService
    {
        private readonly IIGDBImportService _importService;
        private readonly IImportJobRunRepository _jobRunRepository;
        private readonly IImportStatisticsRepository _statisticsRepository;
        private readonly ILogger<BackgroundJobService> _logger;
        private readonly IBackgroundJobClient _backgroundJobClient;
        private readonly IRecurringJobManager _recurringJobManager;
        private static readonly RecurringJobOptions UtcJob = new() { TimeZone = TimeZoneInfo.Utc };

        // Game imports write the same tables and share IGDB's rate limit, so only one runs at a time.
        // The app runs a single Hangfire server in one container, so an in-process lock covers all its workers.
        private static readonly SemaphoreSlim GamesImportLock = new(1, 1);

        // Job type constants
        private const string JOB_TYPE_GAMES_WITH_POPULARITY = "GamesWithPopularity";
        private const string JOB_TYPE_BASE_DATA = "BaseData";
        private const string JOB_TYPE_FULL_SYNC = "FullDatabaseSync";
        private const string JOB_TYPE_RATING_BACKFILL = "RatingBackfill";
        private const string JOB_TYPE_STEAM_APP_ID_BACKFILL = "SteamAppIdBackfill";
        private const string JOB_TYPE_PSN_TITLE_ID_BACKFILL = "PsnTitleIdBackfill";
        private const string JOB_TYPE_ADULT_FLAG_BACKFILL = "AdultFlagBackfill";

        private readonly ISteamStoreImportService _steamStoreImportService;

        public BackgroundJobService(
            IIGDBImportService importService,
            IImportJobRunRepository jobRunRepository,
            IImportStatisticsRepository statisticsRepository,
            ILogger<BackgroundJobService> logger,
            IBackgroundJobClient backgroundJobClient,
            IRecurringJobManager recurringJobManager,
            ISteamStoreImportService steamStoreImportService)
        {
            _importService = importService;
            _steamStoreImportService = steamStoreImportService;
            _jobRunRepository = jobRunRepository;
            _statisticsRepository = statisticsRepository;
            _logger = logger;
            _backgroundJobClient = backgroundJobClient;
            _recurringJobManager = recurringJobManager;
        }

        public async Task SetupRecurringJobsAsync()
        {
            _logger.LogInformation("Setting up recurring import jobs");

            // Clear any existing recurring jobs to avoid duplicates
            RecurringJob.RemoveIfExists("import-games");
            RecurringJob.RemoveIfExists("import-genres");
            RecurringJob.RemoveIfExists("import-companies");
            RecurringJob.RemoveIfExists("import-platforms");
            RecurringJob.RemoveIfExists("import-popularity");
            RecurringJob.RemoveIfExists("full-import-weekly");
            RecurringJob.RemoveIfExists("weekly-incremental-games");
            RecurringJob.RemoveIfExists("weekly-incremental-genres");
            RecurringJob.RemoveIfExists("weekly-incremental-companies");
            RecurringJob.RemoveIfExists("weekly-incremental-platforms");
            RecurringJob.RemoveIfExists("weekly-incremental-popularity");

            // Initialize default statistics if they don't exist
            await InitializeDefaultStatistics();

            // 1. Weekly incremental games with popularity import - Every Monday at 2 AM UTC
            _logger.LogInformation("Setting up weekly incremental games with popularity import");
            _recurringJobManager.AddOrUpdate<BackgroundJobService>(
                "weekly-games-with-popularity",
                "import",
                service => service.ExecuteIncrementalGamesWithPopularityImport(),
                "0 2 * * 1", // Every Monday at 2 AM UTC
                UtcJob
            );

            // 2. Weekly incremental base data import - Every Monday at 1 AM UTC (runs before games)
            _logger.LogInformation("Setting up weekly incremental base data import");
            _recurringJobManager.AddOrUpdate<BackgroundJobService>(
                "weekly-base-data",
                "import",
                service => service.ExecuteIncrementalBaseDataImport(),
                "0 1 * * 1", // Every Monday at 1 AM UTC (before games)
                UtcJob
            );

            // 3. Full database sync - Every 6 months on the 1st at 3 AM UTC
            _logger.LogInformation("Setting up biannual full database sync");
            _recurringJobManager.AddOrUpdate<BackgroundJobService>(
                "biannual-full-sync",
                "import",
                service => service.ExecuteFullDatabaseSync(),
                "0 3 1 1,7 *", // January 1st and July 1st at 3 AM UTC
                UtcJob
            );

            // 4. One-time full base-data sync — registered so it has a "Trigger now"
            //    button in the Hangfire UI. The cron points at Jan 1 03:00 UTC every
            //    year so it almost never auto-fires; you trigger it manually after a
            //    fresh deploy. (Standard 5-field cron — Hangfire's parser rejects '?'.)
            _logger.LogInformation("Setting up manual full base-data sync entry");
            _recurringJobManager.AddOrUpdate<BackgroundJobService>(
                "manual-full-base-data-sync",
                "import",
                service => service.ManualFullBaseDataSync(),
                "0 3 1 1 *",
                UtcJob
            );

            // 5. Rating backfill: registered for a "Trigger now" button, and enqueued once
            //    automatically until a run has succeeded.
            _recurringJobManager.AddOrUpdate<BackgroundJobService>(
                "manual-rating-backfill",
                "import",
                service => service.BackfillMissingRatings(),
                "0 3 1 1 *",
                UtcJob
            );
            var lastBackfill = await _jobRunRepository.GetLastSuccessfulByJobTypeAsync(JOB_TYPE_RATING_BACKFILL);
            // A restart mid-run leaves that run to Hangfire's own retry; don't queue a second one.
            var recentlyStarted = (await _jobRunRepository.GetByStatusAsync(ImportJobStatus.Running))
                .Any(j => j.JobType == JOB_TYPE_RATING_BACKFILL && j.StartedAt > DateTime.UtcNow.AddHours(-1));
            if (lastBackfill == null && !recentlyStarted)
            {
                _logger.LogInformation("No successful rating backfill yet; enqueueing one");
                _backgroundJobClient.Enqueue<BackgroundJobService>(service => service.BackfillMissingRatings());
            }

            // 6. Steam app id backfill (for "Play on Steam" and Steam library import): same pattern.
            //    New and updated games get their app id during the normal imports.
            _recurringJobManager.AddOrUpdate<BackgroundJobService>(
                "manual-steam-app-id-backfill",
                "import",
                service => service.BackfillSteamAppIds(),
                "0 3 1 1 *",
                UtcJob
            );
            var lastSteamBackfill = await _jobRunRepository.GetLastSuccessfulByJobTypeAsync(JOB_TYPE_STEAM_APP_ID_BACKFILL);
            var steamRecentlyStarted = (await _jobRunRepository.GetByStatusAsync(ImportJobStatus.Running))
                .Any(j => j.JobType == JOB_TYPE_STEAM_APP_ID_BACKFILL && j.StartedAt > DateTime.UtcNow.AddHours(-1));
            if (lastSteamBackfill == null && !steamRecentlyStarted)
            {
                _logger.LogInformation("No successful Steam app id backfill yet; enqueueing one");
                _backgroundJobClient.Enqueue<BackgroundJobService>(service => service.BackfillSteamAppIds());
            }

            // 7. PSN title id backfill (for matching PlayStation library games to the catalogue): same pattern.
            _recurringJobManager.AddOrUpdate<BackgroundJobService>(
                "manual-psn-title-id-backfill",
                "import",
                service => service.BackfillPsnTitleIds(),
                "0 3 1 1 *",
                UtcJob
            );
            var lastPsnBackfill = await _jobRunRepository.GetLastSuccessfulByJobTypeAsync(JOB_TYPE_PSN_TITLE_ID_BACKFILL);
            var psnRecentlyStarted = (await _jobRunRepository.GetByStatusAsync(ImportJobStatus.Running))
                .Any(j => j.JobType == JOB_TYPE_PSN_TITLE_ID_BACKFILL && j.StartedAt > DateTime.UtcNow.AddHours(-1));
            if (lastPsnBackfill == null && !psnRecentlyStarted)
            {
                _logger.LogInformation("No successful PSN title id backfill yet; enqueueing one");
                _backgroundJobClient.Enqueue<BackgroundJobService>(service => service.BackfillPsnTitleIds());
            }

            // 8. Adult flag backfill (hides adult games for viewers who didn't opt in): same pattern.
            //    New and updated games get the flag during the normal imports.
            _recurringJobManager.AddOrUpdate<BackgroundJobService>(
                "manual-adult-flag-backfill",
                "import",
                service => service.BackfillAdultFlags(),
                "0 3 1 1 *",
                UtcJob
            );
            var lastAdultBackfill = await _jobRunRepository.GetLastSuccessfulByJobTypeAsync(JOB_TYPE_ADULT_FLAG_BACKFILL);
            var adultRecentlyStarted = (await _jobRunRepository.GetByStatusAsync(ImportJobStatus.Running))
                .Any(j => j.JobType == JOB_TYPE_ADULT_FLAG_BACKFILL && j.StartedAt > DateTime.UtcNow.AddHours(-1));
            if (lastAdultBackfill == null && !adultRecentlyStarted)
            {
                _logger.LogInformation("No successful adult flag backfill yet; enqueueing one");
                _backgroundJobClient.Enqueue<BackgroundJobService>(service => service.BackfillAdultFlags());
            }

            _logger.LogInformation("Recurring jobs setup completed successfully");
        }

        public async Task<object> GetJobStatusAsync()
        {
            var recentJobs = await _jobRunRepository.GetByDateRangeAsync(
                DateTime.UtcNow.AddDays(-7), 
                DateTime.UtcNow
            );

            var runningJobs = await _jobRunRepository.GetByStatusAsync(ImportJobStatus.Running);
            var queuedJobs = await _jobRunRepository.GetByStatusAsync(ImportJobStatus.Queued);

            return new
            {
                RecentJobs = recentJobs.Take(10).Select(job => new
                {
                    job.Id,
                    job.JobType,
                    job.Status,
                    job.StartedAt,
                    job.CompletedAt,
                    job.Duration,
                    job.RecordsProcessed,
                    job.RecordsAdded,
                    job.RecordsUpdated,
                    job.RecordsFailed,
                    job.ErrorMessage,
                    job.IsSuccessful
                }),
                RunningJobs = runningJobs.Select(job => new
                {
                    job.Id,
                    job.JobType,
                    job.StartedAt,
                    job.RecordsProcessed
                }),
                QueuedJobs = queuedJobs.Count(),
                TotalJobsLastWeek = recentJobs.Count(),
                SuccessfulJobsLastWeek = recentJobs.Count(j => j.IsSuccessful),
                FailedJobsLastWeek = recentJobs.Count(j => j.Status == ImportJobStatus.Failed)
            };
        }

        public async Task<object> GetImportStatisticsAsync()
        {
            var stats = await _statisticsRepository.GetAllAsync();
            
            return new
            {
                Statistics = stats.Select(s => new
                {
                    s.DataType,
                    s.TotalRecords,
                    s.LastSuccessfulImport,
                    s.LastIGDBUpdateDate,
                    s.NextScheduledImport,
                    s.AutoImportEnabled,
                    s.ImportFrequencyDays,
                    s.AverageImportDuration,
                    s.SuccessfulImports,
                    s.FailedImports,
                    SuccessRate = s.SuccessfulImports + s.FailedImports > 0 
                        ? (double)s.SuccessfulImports / (s.SuccessfulImports + s.FailedImports) * 100 
                        : 0
                }),
                LastUpdate = DateTime.UtcNow
            };
        }

        // Background job execution methods (these will be called by Hangfire)

        [AutomaticRetry(Attempts = 2)]
        [DisplayName("?? Incremental Games with Popularity Import")]
        public Task ExecuteIncrementalGamesWithPopularityImport() =>
            RunExclusiveGamesImport("Incremental games import", RunIncrementalGamesWithPopularityImport);

        private async Task RunIncrementalGamesWithPopularityImport()
        {
            var jobRun = await StartJobRun(JOB_TYPE_GAMES_WITH_POPULARITY);
            
            try
            {
                _logger.LogInformation("Starting incremental games with popularity import job {JobId}", jobRun.Id);
                
                // Get last successful import to determine what to import
                var lastSuccessful = await _jobRunRepository.GetLastSuccessfulByJobTypeAsync(JOB_TYPE_GAMES_WITH_POPULARITY);
                var lastUpdateDate = lastSuccessful?.LastUpdateDate ?? DateTime.UtcNow.AddDays(-7); // Default to 1 week ago
                
                jobRun.LastUpdateDate = lastUpdateDate;
                jobRun.Metadata = JsonSerializer.Serialize(new { IncrementalFrom = lastUpdateDate });
                await _jobRunRepository.UpdateAsync(jobRun);

                await ExecuteImportStep(jobRun, "Games with Popularity (Incremental)", 
                    async () => await _importService.ImportGamesIncrementalWithPopularityAsync(lastUpdateDate));

                await CompleteJobRun(jobRun, true);
                _logger.LogInformation("Incremental games with popularity import job {JobId} completed successfully", jobRun.Id);
            }
            catch (Exception ex)
            {
                await CompleteJobRun(jobRun, false, ex.Message, ex.ToString());
                _logger.LogError(ex, "Incremental games with popularity import job {JobId} failed", jobRun.Id);
                throw;
            }
        }

        [AutomaticRetry(Attempts = 2)]
        [DisplayName("?? Incremental Base Data Import")]
        public async Task ExecuteIncrementalBaseDataImport()
        {
            var jobRun = await StartJobRun(JOB_TYPE_BASE_DATA);
            
            try
            {
                _logger.LogInformation("Starting incremental base data import job {JobId}", jobRun.Id);
                
                // Get last successful import to determine what to import
                var lastSuccessful = await _jobRunRepository.GetLastSuccessfulByJobTypeAsync(JOB_TYPE_BASE_DATA);
                var lastUpdateDate = lastSuccessful?.LastUpdateDate ?? DateTime.UtcNow.AddDays(-7); // Default to 1 week ago
                
                jobRun.LastUpdateDate = lastUpdateDate;
                jobRun.Metadata = JsonSerializer.Serialize(new { IncrementalFrom = lastUpdateDate });
                await _jobRunRepository.UpdateAsync(jobRun);

                await ExecuteImportStep(jobRun, "Base Data (Incremental)", 
                    async () => await _importService.ImportBaseDataIncrementalAsync(lastUpdateDate));

                await CompleteJobRun(jobRun, true);
                _logger.LogInformation("Incremental base data import job {JobId} completed successfully", jobRun.Id);
            }
            catch (Exception ex)
            {
                await CompleteJobRun(jobRun, false, ex.Message, ex.ToString());
                _logger.LogError(ex, "Incremental base data import job {JobId} failed", jobRun.Id);
                throw;
            }
        }

        [AutomaticRetry(Attempts = 2)]
        [DisplayName("?? Full Database Sync")]
        public Task ExecuteFullDatabaseSync() =>
            RunExclusiveGamesImport("Full database sync", RunFullDatabaseSync);

        private async Task RunFullDatabaseSync()
        {
            var jobRun = await StartJobRun(JOB_TYPE_FULL_SYNC);
            
            try
            {
                _logger.LogInformation("Starting full database sync job {JobId}", jobRun.Id);

                await ExecuteImportStep(jobRun, "Full Database Sync (All Missing Games)", 
                    async () => await _importService.ImportAllGamesFullSyncAsync());

                await CompleteJobRun(jobRun, true);
                _logger.LogInformation("Full database sync job {JobId} completed successfully", jobRun.Id);
            }
            catch (Exception ex)
            {
                await CompleteJobRun(jobRun, false, ex.Message, ex.ToString());
                _logger.LogError(ex, "Full database sync job {JobId} failed", jobRun.Id);
                throw;
            }
        }

        // Manual job methods (can be triggered from Hangfire dashboard)

        /// <summary>
        /// MANUAL JOB: Incremental import for all games with popularity data
        /// This job can be manually triggered from Hangfire dashboard
        /// </summary>
        [AutomaticRetry(Attempts = 1)]
        [DisplayName("?? MANUAL: Incremental Games with Popularity Import")]
        public async Task ManualIncrementalGamesWithPopularityImport()
        {
            await ExecuteIncrementalGamesWithPopularityImport();
        }

        /// <summary>
        /// MANUAL JOB: Incremental import for base data (genres, companies, platforms)
        /// This job can be manually triggered from Hangfire dashboard
        /// </summary>
        [AutomaticRetry(Attempts = 1)]
        [DisplayName("?? MANUAL: Incremental Base Data Import")]
        public async Task ManualIncrementalBaseDataImport()
        {
            await ExecuteIncrementalBaseDataImport();
        }

        /// <summary>
        /// MANUAL JOB: FULL base-data sync — ignores the 7-day date filter so a fresh
        /// database gets ALL genres / platforms / companies from IGDB. Run this ONCE
        /// after first deploying to a new environment, before the games import.
        /// </summary>
        [AutomaticRetry(Attempts = 1)]
        [DisplayName("?? MANUAL: Full Base Data Sync (One-Time Only)")]
        public async Task ManualFullBaseDataSync()
        {
            var jobRun = await StartJobRun(JOB_TYPE_BASE_DATA);
            try
            {
                _logger.LogInformation("Starting FULL base-data sync (no date filter) job {JobId}", jobRun.Id);

                // unix timestamp 0 = 1970-01-01 → IGDB returns everything ever
                var allTime = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                jobRun.LastUpdateDate = allTime;
                jobRun.Metadata = JsonSerializer.Serialize(new { Mode = "FullBaseDataSync", From = allTime });
                await _jobRunRepository.UpdateAsync(jobRun);

                await ExecuteImportStep(jobRun, "Base Data (Full Sync)",
                    async () => await _importService.ImportBaseDataIncrementalAsync(allTime));

                await CompleteJobRun(jobRun, true);
                _logger.LogInformation("Full base-data sync job {JobId} completed successfully", jobRun.Id);
            }
            catch (Exception ex)
            {
                await CompleteJobRun(jobRun, false, ex.Message, ex.ToString());
                _logger.LogError(ex, "Full base-data sync job {JobId} failed", jobRun.Id);
                throw;
            }
        }

        /// <summary>
        /// One-time job: games imported before ratings were requested from IGDB have Rating = 0.
        /// Enqueued automatically at startup until it has succeeded once; can also be triggered
        /// from the Hangfire dashboard.
        /// </summary>
        /// <summary>
        /// One-time job: stores Steam app ids on games imported before they were requested from IGDB.
        /// Enqueued automatically at startup until it has succeeded once.
        /// </summary>
        [AutomaticRetry(Attempts = 2)]
        [DisableConcurrentExecution(timeoutInSeconds: 30)]
        [DisplayName("Backfill Steam app ids")]
        public async Task BackfillSteamAppIds()
        {
            var jobRun = await StartJobRun(JOB_TYPE_STEAM_APP_ID_BACKFILL);
            try
            {
                var updated = 0;
                await ExecuteImportStep(jobRun, "Steam app id backfill",
                    async () => { updated = await _importService.BackfillSteamAppIdsAsync(); });

                jobRun.Metadata = JsonSerializer.Serialize(new { SteamAppIdsSet = updated });
                await _jobRunRepository.UpdateAsync(jobRun);
                await CompleteJobRun(jobRun, true);
                _logger.LogInformation("Steam app id backfill job {JobId} set app ids for {Count} games", jobRun.Id, updated);
            }
            catch (Exception ex)
            {
                await CompleteJobRun(jobRun, false, ex.Message, ex.ToString());
                _logger.LogError(ex, "Steam app id backfill job {JobId} failed", jobRun.Id);
                throw;
            }
        }

        /// <summary>
        /// One-time job: stores PSN title ids on catalogue games from IGDB's PlayStation Store entries.
        /// Enqueued automatically at startup until it has succeeded once.
        /// </summary>
        [AutomaticRetry(Attempts = 2)]
        [DisableConcurrentExecution(timeoutInSeconds: 30)]
        [DisplayName("Backfill PSN title ids")]
        public async Task BackfillPsnTitleIds()
        {
            var jobRun = await StartJobRun(JOB_TYPE_PSN_TITLE_ID_BACKFILL);
            try
            {
                var added = 0;
                await ExecuteImportStep(jobRun, "PSN title id backfill",
                    async () => { added = await _importService.BackfillPsnTitleIdsAsync(); });

                jobRun.Metadata = JsonSerializer.Serialize(new { PsnTitleIdsAdded = added });
                await _jobRunRepository.UpdateAsync(jobRun);
                await CompleteJobRun(jobRun, true);
                _logger.LogInformation("PSN title id backfill job {JobId} added {Count} title ids", jobRun.Id, added);
            }
            catch (Exception ex)
            {
                await CompleteJobRun(jobRun, false, ex.Message, ex.ToString());
                _logger.LogError(ex, "PSN title id backfill job {JobId} failed", jobRun.Id);
                throw;
            }
        }

        /// <summary>
        /// One-time job: sets Game.IsAdult on games imported before the flag existed, from IGDB (themes, age
        /// ratings) and, for games only Steam knows, from Steam's content descriptors. Only sets flags, never clears.
        /// Enqueued automatically at startup until it has succeeded once.
        /// </summary>
        [AutomaticRetry(Attempts = 2)]
        [DisableConcurrentExecution(timeoutInSeconds: 30)]
        [DisplayName("Backfill adult game flags")]
        public async Task BackfillAdultFlags()
        {
            var jobRun = await StartJobRun(JOB_TYPE_ADULT_FLAG_BACKFILL);
            try
            {
                int fromIgdb = 0, fromSteam = 0;
                await ExecuteImportStep(jobRun, "Adult flag backfill (IGDB)",
                    async () => { fromIgdb = await _importService.BackfillAdultFlagsAsync(); });
                await ExecuteImportStep(jobRun, "Adult flag backfill (Steam store)",
                    async () => { fromSteam = await _steamStoreImportService.BackfillAdultFlagsAsync(); });

                jobRun.Metadata = JsonSerializer.Serialize(new { FlaggedFromIgdb = fromIgdb, FlaggedFromSteam = fromSteam });
                await _jobRunRepository.UpdateAsync(jobRun);
                await CompleteJobRun(jobRun, true);
                _logger.LogInformation("Adult flag backfill job {JobId} flagged {Igdb} games from IGDB and {Steam} from Steam",
                    jobRun.Id, fromIgdb, fromSteam);
            }
            catch (Exception ex)
            {
                await CompleteJobRun(jobRun, false, ex.Message, ex.ToString());
                _logger.LogError(ex, "Adult flag backfill job {JobId} failed", jobRun.Id);
                throw;
            }
        }

        [AutomaticRetry(Attempts = 2)]
        [DisableConcurrentExecution(timeoutInSeconds: 30)] // never two at once: they'd hit IGDB's rate limit
        [DisplayName("Backfill missing game ratings")]
        public async Task BackfillMissingRatings()
        {
            var jobRun = await StartJobRun(JOB_TYPE_RATING_BACKFILL);
            try
            {
                var updated = 0;
                await ExecuteImportStep(jobRun, "Rating backfill",
                    async () => { updated = await _importService.BackfillMissingRatingsAsync(); });

                jobRun.Metadata = JsonSerializer.Serialize(new { RatingsSet = updated });
                await _jobRunRepository.UpdateAsync(jobRun);
                await CompleteJobRun(jobRun, true);
                _logger.LogInformation("Rating backfill job {JobId} set ratings for {Count} games", jobRun.Id, updated);
            }
            catch (Exception ex)
            {
                await CompleteJobRun(jobRun, false, ex.Message, ex.ToString());
                _logger.LogError(ex, "Rating backfill job {JobId} failed", jobRun.Id);
                throw;
            }
        }

        /// <summary>
        /// MANUAL JOB: One-time full database sync
        /// This job can be manually triggered from Hangfire dashboard
        /// Use this ONCE to import all games that don't exist in database
        /// </summary>
        [AutomaticRetry(Attempts = 1)]
        [DisplayName("?? MANUAL: Full Database Sync (One-Time Only)")]
        public async Task ManualFullDatabaseSync()
        {
            await ExecuteFullDatabaseSync();
        }

        // Helper methods

        /// <summary>
        /// Runs a game import unless another one is already running; then this run is skipped
        /// (logged, not failed, so Hangfire does not retry it on top of the running import).
        /// </summary>
        private async Task RunExclusiveGamesImport(string jobName, Func<Task> run)
        {
            if (!await GamesImportLock.WaitAsync(TimeSpan.Zero))
            {
                _logger.LogWarning("{JobName} skipped: another game import is still running", jobName);
                return;
            }

            try
            {
                await run();
            }
            finally
            {
                GamesImportLock.Release();
            }
        }

        private async Task<ImportJobRun> StartJobRun(string jobType)
        {
            var jobRun = new ImportJobRun
            {
                Id = Guid.NewGuid(),
                JobType = jobType,
                Status = ImportJobStatus.Running,
                StartedAt = DateTime.UtcNow
            };

            return await _jobRunRepository.CreateAsync(jobRun);
        }

        private async Task CompleteJobRun(ImportJobRun jobRun, bool success, string? errorMessage = null, string? errorDetails = null)
        {
            jobRun.Status = success ? ImportJobStatus.Completed : ImportJobStatus.Failed;
            jobRun.CompletedAt = DateTime.UtcNow;
            jobRun.ErrorMessage = errorMessage;
            jobRun.ErrorDetails = errorDetails;

            await _jobRunRepository.UpdateAsync(jobRun);

            // Update statistics
            var duration = jobRun.Duration ?? TimeSpan.Zero;
            await _statisticsRepository.UpdateImportStatsAsync(jobRun.JobType, duration, success);

            if (success)
            {
                await _statisticsRepository.UpdateLastSuccessfulImportAsync(jobRun.JobType, DateTime.UtcNow);
            }
        }

        private async Task ExecuteImportStep(ImportJobRun jobRun, string stepName, Func<Task> importAction)
        {
            _logger.LogInformation("Executing step: {StepName} for job {JobId}", stepName, jobRun.Id);
            
            var stepStart = DateTime.UtcNow;
            await importAction();
            var stepDuration = DateTime.UtcNow - stepStart;
            
            // Update job progress
            jobRun.RecordsProcessed += 1; // Simple increment for now
            jobRun.Metadata = JsonSerializer.Serialize(new { 
                CurrentStep = stepName, 
                StepDuration = stepDuration,
                LastUpdated = DateTime.UtcNow 
            });
            
            await _jobRunRepository.UpdateAsync(jobRun);
            
            _logger.LogInformation("Completed step: {StepName} in {Duration}", stepName, stepDuration);
        }

        private async Task InitializeDefaultStatistics()
        {
            var dataTypes = new[] { JOB_TYPE_GAMES_WITH_POPULARITY, JOB_TYPE_BASE_DATA, JOB_TYPE_FULL_SYNC };
            
            foreach (var dataType in dataTypes)
            {
                var existing = await _statisticsRepository.GetByDataTypeAsync(dataType);
                if (existing == null)
                {
                    var stats = new ImportStatistics
                    {
                        Id = Guid.NewGuid(),
                        DataType = dataType,
                        TotalRecords = 0,
                        AutoImportEnabled = dataType != JOB_TYPE_FULL_SYNC, // Full sync is manual only
                        ImportFrequencyDays = dataType == JOB_TYPE_FULL_SYNC ? 0 : 7, // Full sync doesn't repeat
                        SuccessfulImports = 0,
                        FailedImports = 0
                    };
                    
                    await _statisticsRepository.CreateOrUpdateAsync(stats);
                }
            }
        }
    }
}