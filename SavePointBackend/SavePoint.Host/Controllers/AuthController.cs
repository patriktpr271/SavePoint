using Microsoft.AspNetCore.RateLimiting;
using SavePoint.Host.Configuration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SavePoint.BusinessLogic.Services.Interfaces;
using SavePoint.Common.Dtos.Users;
using SavePoint.Entities.Users;

namespace SavePoint.Host.Controllers
{
    [ApiController]
    [Route("api/auth")]
    public class AuthController : ControllerBase
    {
        private readonly IUserService _userService;
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly UserManager<ApplicationUser> _userManager;

        public AuthController(
            IUserService userService, 
            SignInManager<ApplicationUser> signInManager, 
            UserManager<ApplicationUser> userManager)
        {
            _userService = userService;
            _signInManager = signInManager;
            _userManager = userManager;
        }

        [EnableRateLimiting(HostingConfiguration.AuthRateLimitPolicy)]
        [HttpPost("register")]
        public async Task<IActionResult> Register([FromBody] RegisterDto dto)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var result = await _userService.RegisterAsync(dto);
            
            if (result.Succeeded)
            {
                // Add new users to the "User" role by default
                var user = await _userManager.FindByEmailAsync(dto.Email);
                if (user != null)
                {
                    await _userManager.AddToRoleAsync(user, "User");
                }
                
                return Ok(new { message = "Registration successful" });
            }

            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Description);
            }

            return BadRequest(ModelState);
        }

        [EnableRateLimiting(HostingConfiguration.AuthRateLimitPolicy)]
        [HttpPost("login")]
        public async Task<IActionResult> Login([FromBody] LoginDto dto)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            ApplicationUser? user = null;
            
            user = await _userManager.FindByEmailAsync(dto.EmailOrUsername);
            
            if (user == null)
            {
                user = await _userManager.FindByNameAsync(dto.EmailOrUsername);
            }

            if (user == null)
            {
                return BadRequest(new { message = "Invalid email/username or password" });
            }

            var result = await _signInManager.PasswordSignInAsync(user.UserName!, dto.Password, dto.RememberMe, lockoutOnFailure: true);
            
            if (result.Succeeded)
            {
                var roles = await _userManager.GetRolesAsync(user);
                
                return Ok(new 
                { 
                    message = "Login successful",
                    user = new 
                    {
                        id = user.Id,
                        username = user.UserName,
                        email = user.Email,
                        displayName = user.DisplayName,
                        roles = roles
                    }
                });
            }

            if (result.IsLockedOut)
            {
                // Suspension (admin area) locks the account until the end of time; failed
                // sign-ins lock it for a few minutes (Identity lockout settings).
                var suspended = user.LockoutEnd.HasValue && user.LockoutEnd.Value > DateTimeOffset.UtcNow.AddYears(1);
                return BadRequest(new
                {
                    message = suspended
                        ? "This account is suspended. Contact the SavePoint admins if you think this is a mistake."
                        : "Too many failed sign-ins. Wait a few minutes, then try again."
                });
            }

            if (result.IsNotAllowed)
            {
                return BadRequest(new { message = "Sign in not allowed. Please confirm your email or phone number." });
            }

            if (result.RequiresTwoFactor)
            {
                return BadRequest(new { message = "Two-factor authentication required" });
            }

            return BadRequest(new { message = "Invalid email/username or password" });
        }

        [HttpPost("logout")]
        [Authorize]
        public async Task<IActionResult> Logout()
        {
            await _signInManager.SignOutAsync();
            return Ok(new { message = "Logout successful" });
        }

        [HttpGet("me")]
        [Authorize]
        public async Task<IActionResult> GetCurrentUser()
        {
            var user = await _userManager.GetUserAsync(User);
            
            if (user == null)
            {
                return Unauthorized();
            }

            var roles = await _userManager.GetRolesAsync(user);

            return Ok(new 
            {
                id = user.Id,
                username = user.UserName,
                email = user.Email,
                displayName = user.DisplayName,
                bio = user.Bio,
                roles = roles
            });
        }
    }
}