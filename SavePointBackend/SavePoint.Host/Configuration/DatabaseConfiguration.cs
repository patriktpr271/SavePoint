using Microsoft.EntityFrameworkCore;
using SavePoint.DAL.Contexts;
using SavePoint.Host.Services;

namespace SavePoint.Host.Configuration
{
    public static class DatabaseConfiguration
    {
        public static IServiceCollection AddDatabaseServices(this IServiceCollection services, IConfiguration configuration)
        {
            var connectionString = configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException("Connection string 'DefaultConnection' is missing.");

            // Bounded pool: under a flood, requests wait for a connection instead of opening more
            // than the small PostgreSQL container (256 MB) can handle. Values already in the
            // connection string win.
            var builder = new Npgsql.NpgsqlConnectionStringBuilder(connectionString);
            if (!HasKey(connectionString, "Maximum Pool Size", "Max Pool Size", "MaxPoolSize"))
                builder.MaxPoolSize = configuration.GetValue("Database:MaxPoolSize", 30);
            if (!HasKey(connectionString, "Timeout"))
                builder.Timeout = 15; // seconds to wait for a connection

            services.AddDbContext<ApplicationDbContext>(options =>
                options.UseNpgsql(builder.ConnectionString, npgsql =>
                {
                    // Long enough for import batches, short enough that stuck queries don't pile up.
                    npgsql.CommandTimeout(configuration.GetValue("Database:CommandTimeoutSeconds", 60));
                    // Few retries: when the database is overloaded, retrying multiplies the load.
                    npgsql.EnableRetryOnFailure(
                        maxRetryCount: 3,
                        maxRetryDelay: TimeSpan.FromSeconds(5),
                        errorCodesToAdd: null);
                }));

            services.AddScoped<DatabaseSeederService>();
            return services;
        }

        private static bool HasKey(string connectionString, params string[] keys) =>
            connectionString.Split(';').Select(part => part.Split('=')[0].Trim())
                .Any(name => keys.Any(k => string.Equals(name, k, StringComparison.OrdinalIgnoreCase)));

        public static async Task<WebApplication> SeedDatabaseAsync(this WebApplication app)
        {
            using var scope = app.Services.CreateScope();

            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            // Migrations are written for PostgreSQL. Other providers (the SQLite used by the
            // integration tests) just get the schema created from the model.
            if (db.Database.IsNpgsql())
                await db.Database.MigrateAsync();
            else
                await db.Database.EnsureCreatedAsync();

            var seeder = scope.ServiceProvider.GetRequiredService<DatabaseSeederService>();
            await seeder.SeedAsync();

            return app;
        }
    }
}