using Hangfire;
using Hangfire.Dashboard;
using Hangfire.PostgreSql;

namespace SavePoint.Host.Configuration
{
    public static class HangfireConfiguration
    {
        /// <summary>
        /// Registers Hangfire services with SQL Server storage
        /// </summary>
        /// <param name="services">The service collection</param>
        /// <param name="configuration">The application configuration</param>
        /// <param name="environment">The hosting environment</param>
        /// <returns>The configured service collection</returns>
        public static IServiceCollection AddHangfireServices(
            this IServiceCollection services, 
            IConfiguration configuration, 
            IHostEnvironment environment)
        {
            // Skip Hangfire registration in test environment
            if (environment.IsEnvironment("Test"))
            {
                return services;
            }

            // Get connection string
            var connectionString = configuration.GetConnectionString("DefaultConnection");

            // Hangfire keeps its jobs in the same PostgreSQL database, in its own schema.
            services.AddHangfire(config =>
                config
                    .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
                    .UseSimpleAssemblyNameTypeSerializer()
                    .UseRecommendedSerializerSettings()
                    .UsePostgreSqlStorage(
                        options => options.UseNpgsqlConnection(connectionString),
                        new PostgreSqlStorageOptions
                        {
                            SchemaName = "hangfire",
                            QueuePollInterval = TimeSpan.FromSeconds(15),
                            InvisibilityTimeout = TimeSpan.FromMinutes(30),
                            PrepareSchemaIfNecessary = true,
                        }));

            // Few workers by default: imports are I/O-bound and the home server is memory-tight.
            services.AddHangfireServer(options =>
            {
                options.WorkerCount = configuration.GetValue("Hangfire:WorkerCount", 2);
                options.Queues = new[] { "default", "import" };
            });

            // Add job initialization service
            services.AddHostedService<SavePoint.Host.Services.JobInitializationService>();

            return services;
        }

        /// <summary>
        /// Configure Hangfire dashboard and middleware
        /// </summary>
        /// <param name="app">The web application</param>
        /// <returns>The configured application</returns>
        public static WebApplication UseHangfireDashboard(this WebApplication app)
        {
            // Skip Hangfire dashboard in test environment
            if (app.Environment.IsEnvironment("Test"))
            {
                return app;
            }

            // Configure Hangfire Dashboard with authentication
            app.UseHangfireDashboard("/hangfire", new DashboardOptions
            {
                Authorization = new[] { new HangfireDashboardAuthorizationFilter(
                    app.Services.GetRequiredService<AccountOptions>().RequireAdminTwoFactor) },
                DashboardTitle = "SavePoint Background Jobs"
            });

            return app;
        }
    }

    /// <summary>
    /// Custom authorization filter for Hangfire dashboard
    /// Restricts access to authenticated admin users
    /// </summary>
    public class HangfireDashboardAuthorizationFilter : IDashboardAuthorizationFilter
    {
        private readonly bool _requireTwoFactor;

        public HangfireDashboardAuthorizationFilter(bool requireTwoFactor)
        {
            _requireTwoFactor = requireTwoFactor;
        }

        // Same rule as the admin API: Admin role, signed in with two-factor (unless switched off).
        public bool Authorize(DashboardContext context)
        {
            var user = context.GetHttpContext().User;
            return user?.Identity?.IsAuthenticated == true
                && user.IsInRole(SavePoint.BusinessLogic.Services.AdminService.AdminRole)
                && (!_requireTwoFactor || user.SignedInWithTwoFactor());
        }
    }
}