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

            services.AddDbContext<ApplicationDbContext>(options =>
                options.UseNpgsql(connectionString, npgsql =>
                    npgsql.EnableRetryOnFailure(
                        maxRetryCount: 10,
                        maxRetryDelay: TimeSpan.FromSeconds(5),
                        errorCodesToAdd: null)));

            services.AddScoped<DatabaseSeederService>();
            return services;
        }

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