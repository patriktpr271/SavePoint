using Microsoft.AspNetCore.Identity;
using SavePoint.Entities.Users;

namespace SavePoint.Host.Services
{
    public class DatabaseSeederService
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly ILogger<DatabaseSeederService> _logger;
        private readonly IConfiguration _configuration;

        public DatabaseSeederService(
            UserManager<ApplicationUser> userManager,
            RoleManager<IdentityRole> roleManager,
            ILogger<DatabaseSeederService> logger,
            IConfiguration configuration)
        {
            _userManager = userManager;
            _roleManager = roleManager;
            _logger = logger;
            _configuration = configuration;
        }

        public async Task SeedAsync()
        {
            // Create roles if they don't exist
            await CreateRoleIfNotExists("Admin");
            await CreateRoleIfNotExists("User");

            // Create default admin user if it doesn't exist
            await CreateDefaultAdminUser();
        }

        private async Task CreateRoleIfNotExists(string roleName)
        {
            if (!await _roleManager.RoleExistsAsync(roleName))
            {
                var role = new IdentityRole(roleName);
                var result = await _roleManager.CreateAsync(role);
                
                if (result.Succeeded)
                {
                    _logger.LogInformation($"Role '{roleName}' created successfully.");
                }
                else
                {
                    _logger.LogError($"Error creating role '{roleName}': {string.Join(", ", result.Errors.Select(e => e.Description))}");
                }
            }
        }

        private async Task CreateDefaultAdminUser()
        {
            // The admin account comes from configuration (Admin__Password etc. in the environment).
            // Without a password nothing is created: a public site must not ship a known login.
            var adminPassword = _configuration["Admin:Password"];
            if (string.IsNullOrWhiteSpace(adminPassword))
            {
                _logger.LogInformation("Admin:Password not set; skipping admin account creation");
                return;
            }
            var adminEmail = _configuration["Admin:Email"] ?? "admin@savepoint.local";
            var adminUserName = _configuration["Admin:UserName"] ?? "admin";
            const string adminDisplayName = "Administrator";

            var existingAdmin = await _userManager.FindByEmailAsync(adminEmail);
            if (existingAdmin == null)
            {
                var adminUser = new ApplicationUser
                {
                    UserName = adminUserName,
                    Email = adminEmail,
                    DisplayName = adminDisplayName,
                    EmailConfirmed = true,
                    Bio = "Default system administrator account"
                };

                var result = await _userManager.CreateAsync(adminUser, adminPassword);
                if (result.Succeeded)
                {
                    await _userManager.AddToRoleAsync(adminUser, "Admin");
                    _logger.LogInformation("Admin account '{UserName}' created", adminUserName);
                }
                else
                {
                    _logger.LogError($"Error creating default admin user: {string.Join(", ", result.Errors.Select(e => e.Description))}");
                }
            }
        }
    }
}