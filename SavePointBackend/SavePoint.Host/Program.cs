using SavePoint.Host.Configuration;

// Container health check: "dotnet SavePoint.Host.dll healthcheck" (no shell or curl in the image).
if (args.Length > 0 && args[0] == "healthcheck")
{
    return await HostingConfiguration.RunHealthCheckAsync();
}

var builder = WebApplication.CreateBuilder(args);

// Register all application services using the organized configuration classes
builder.Services.AddApplicationServices(builder.Configuration, builder.Environment);

var app = builder.Build();

// Fail at startup, not on the first sign-up, if the account/email settings don't fit together.
app.Services.GetRequiredService<AccountOptions>();

// Seed the database
await app.SeedDatabaseAsync();

// Configure the web API pipeline
app.ConfigureWebApiPipeline();

await app.RunAsync();
return 0;

// Make the Program class accessible to test projects
public partial class Program { }
