using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Memory;
using SavePoint.BusinessLogic.Services.Interfaces;
using SavePoint.Common.Dtos.Users;
using SavePoint.Entities.Users;
using SavePoint.Host.Configuration;

namespace SavePoint.Host.Controllers
{
    /// <summary>
    /// Sign-up, sign-in (with optional two-factor), email confirmation and password reset.
    /// Two-factor setup is in <see cref="TwoFactorController"/>.
    /// </summary>
    [ApiController]
    [Route("api/auth")]
    public class AuthController : ControllerBase
    {
        /// <summary>At most one confirmation or reset email per account in this window, so nobody can flood an inbox.</summary>
        internal static readonly TimeSpan EmailCooldown = TimeSpan.FromMinutes(5);

        private const string InvalidCredentials = "Invalid email/username or password";
        private const string InvalidLink = "This link is invalid or has expired. Ask for a new one.";

        private readonly IUserService _userService;
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IEmailSender<ApplicationUser> _emailSender;
        private readonly AccountOptions _account;
        private readonly IMemoryCache _cache;
        private readonly ILogger<AuthController> _logger;

        public AuthController(
            IUserService userService,
            SignInManager<ApplicationUser> signInManager,
            UserManager<ApplicationUser> userManager,
            IEmailSender<ApplicationUser> emailSender,
            AccountOptions account,
            IMemoryCache cache,
            ILogger<AuthController> logger)
        {
            _userService = userService;
            _signInManager = signInManager;
            _userManager = userManager;
            _emailSender = emailSender;
            _account = account;
            _cache = cache;
            _logger = logger;
        }

        // ---- Sign-up and email confirmation ------------------------------------------------------

        [EnableRateLimiting(HostingConfiguration.AuthRateLimitPolicy)]
        [HttpPost("register")]
        public async Task<IActionResult> Register([FromBody] RegisterDto dto)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var result = await _userService.RegisterAsync(dto);

            if (!result.Succeeded)
            {
                foreach (var error in result.Errors)
                {
                    ModelState.AddModelError(string.Empty, error.Description);
                }
                return BadRequest(ModelState);
            }

            var user = await _userManager.FindByEmailAsync(dto.Email);
            if (user != null)
            {
                await _userManager.AddToRoleAsync(user, "User");

                if (_account.RequireConfirmedEmail)
                {
                    await TrySendConfirmationAsync(user);
                }
                else
                {
                    // Without email there is nothing to confirm. Marking the account confirmed keeps it
                    // safe from the unconfirmed-account clean-up if confirmation is switched on later.
                    user.EmailConfirmed = true;
                    await _userManager.UpdateAsync(user);
                }
            }

            return Ok(new
            {
                message = _account.RequireConfirmedEmail
                    ? "Account created. Check your email for the confirmation link."
                    : "Registration successful",
                confirmationRequired = _account.RequireConfirmedEmail,
            });
        }

        [EnableRateLimiting(HostingConfiguration.AuthRateLimitPolicy)]
        [HttpPost("confirm-email")]
        public async Task<IActionResult> ConfirmEmail([FromBody] ConfirmEmailDto dto)
        {
            var user = await _userManager.FindByIdAsync(dto.UserId);
            var token = DecodeToken(dto.Code);
            if (user == null || token == null)
            {
                return BadRequest(new { message = InvalidLink });
            }

            if (user.EmailConfirmed)
            {
                return Ok(new { message = "Your email address is already confirmed. You can sign in." });
            }

            var result = await _userManager.ConfirmEmailAsync(user, token);
            return result.Succeeded
                ? Ok(new { message = "Email address confirmed. You can sign in now." })
                : BadRequest(new { message = InvalidLink });
        }

        /// <summary>Always answers the same way, so it can't be used to find out which addresses have accounts.</summary>
        [EnableRateLimiting(HostingConfiguration.AuthRateLimitPolicy)]
        [HttpPost("resend-confirmation")]
        public async Task<IActionResult> ResendConfirmation([FromBody] EmailOnlyDto dto)
        {
            if (_account.RequireConfirmedEmail)
            {
                var user = await _userManager.FindByEmailAsync(dto.Email);
                if (user != null && !user.EmailConfirmed)
                {
                    await TrySendConfirmationAsync(user);
                }
            }

            return Ok(new { message = "If that address has an unconfirmed account, a new link is on its way." });
        }

        // ---- Password reset ----------------------------------------------------------------------

        /// <summary>Always answers the same way (no account enumeration).</summary>
        [EnableRateLimiting(HostingConfiguration.AuthRateLimitPolicy)]
        [HttpPost("forgot-password")]
        public async Task<IActionResult> ForgotPassword([FromBody] EmailOnlyDto dto)
        {
            var user = await _userManager.FindByEmailAsync(dto.Email);
            if (user != null && user.EmailConfirmed && TryStartCooldown(user.Id, "reset"))
            {
                try
                {
                    var token = EncodeToken(await _userManager.GeneratePasswordResetTokenAsync(user));
                    var link = _account.Link("/reset-password", new Dictionary<string, string> { ["uid"] = user.Id, ["code"] = token });
                    await _emailSender.SendPasswordResetLinkAsync(user, user.Email!, link);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Couldn't send the password reset email for user {UserId}", user.Id);
                }
            }

            return Ok(new { message = "If that address has an account, a reset link is on its way." });
        }

        [EnableRateLimiting(HostingConfiguration.AuthRateLimitPolicy)]
        [HttpPost("reset-password")]
        public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordDto dto)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var user = await _userManager.FindByIdAsync(dto.UserId);
            var token = DecodeToken(dto.Code);
            if (user == null || token == null)
            {
                return BadRequest(new { message = InvalidLink });
            }

            // Also changes the security stamp, which signs the account out everywhere.
            var result = await _userManager.ResetPasswordAsync(user, token, dto.NewPassword);
            if (!result.Succeeded)
            {
                if (result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.InvalidToken)))
                {
                    return BadRequest(new { message = InvalidLink });
                }
                foreach (var error in result.Errors)
                {
                    ModelState.AddModelError(string.Empty, error.Description);
                }
                return BadRequest(ModelState);
            }

            // Failed sign-ins before the reset shouldn't keep the new password locked out.
            // (A suspension is not touched: it is a lockout far in the future, see Login.)
            if (!IsSuspended(user))
            {
                await _userManager.ResetAccessFailedCountAsync(user);
                await _userManager.SetLockoutEndDateAsync(user, null);
            }

            return Ok(new { message = "Password changed. Sign in with your new password." });
        }

        // ---- Sign-in -----------------------------------------------------------------------------

        [EnableRateLimiting(HostingConfiguration.AuthRateLimitPolicy)]
        [HttpPost("login")]
        public async Task<IActionResult> Login([FromBody] LoginDto dto)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var user = await _userManager.FindByEmailAsync(dto.EmailOrUsername)
                ?? await _userManager.FindByNameAsync(dto.EmailOrUsername);

            if (user == null)
            {
                return BadRequest(new { message = InvalidCredentials });
            }

            var result = await _signInManager.PasswordSignInAsync(user.UserName!, dto.Password, dto.RememberMe, lockoutOnFailure: true);

            if (result.Succeeded)
            {
                return Ok(new { message = "Login successful", user = await DescribeAsync(user, signedInWithTwoFactor: false) });
            }

            if (result.RequiresTwoFactor)
            {
                // Password was right; Identity set a short-lived cookie for the second step (login-2fa).
                return Ok(new { requiresTwoFactor = true });
            }

            if (result.IsLockedOut)
            {
                return BadRequest(new { message = LockedOutMessage(user) });
            }

            if (result.IsNotAllowed)
            {
                // Identity refuses unconfirmed accounts before it checks the password. Check it here, so
                // "please confirm your email" is only shown to someone who knows the password.
                if (!await _userManager.CheckPasswordAsync(user, dto.Password))
                {
                    await _userManager.AccessFailedAsync(user);
                    return BadRequest(new { message = InvalidCredentials });
                }
                return BadRequest(new
                {
                    message = "Confirm your email address first. We sent you a link when you signed up.",
                    emailNotConfirmed = true,
                });
            }

            return BadRequest(new { message = InvalidCredentials });
        }

        [EnableRateLimiting(HostingConfiguration.AuthRateLimitPolicy)]
        [HttpPost("login-2fa")]
        public async Task<IActionResult> LoginTwoFactor([FromBody] TwoFactorLoginDto dto)
        {
            var user = await _signInManager.GetTwoFactorAuthenticationUserAsync();
            if (user == null)
            {
                return BadRequest(new { message = "Your sign-in timed out. Enter your password again.", restart = true });
            }

            var result = dto.IsRecoveryCode
                ? await _signInManager.TwoFactorRecoveryCodeSignInAsync(NormalizeRecoveryCode(dto.Code))
                : await _signInManager.TwoFactorAuthenticatorSignInAsync(NormalizeCode(dto.Code), dto.RememberMe, rememberClient: false);

            if (result.Succeeded)
            {
                return Ok(new { message = "Login successful", user = await DescribeAsync(user, signedInWithTwoFactor: true) });
            }

            if (result.IsLockedOut)
            {
                return BadRequest(new { message = LockedOutMessage(user), restart = true });
            }

            return BadRequest(new { message = dto.IsRecoveryCode ? "That recovery code isn't valid." : "That code isn't right. Check your authenticator app and try again." });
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

            return Ok(await DescribeAsync(user, User.SignedInWithTwoFactor()));
        }

        /// <summary>Turns "Show adult games" on or off. Turning it on needs the 18+ confirmation.</summary>
        [HttpPut("me/content-settings")]
        [Authorize]
        public async Task<IActionResult> UpdateContentSettings([FromBody] ContentSettingsDto dto)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return Unauthorized();
            }

            if (dto.ShowAdultGames && !dto.ConfirmAdult)
            {
                return BadRequest(new { message = "Confirm that you are 18 or older to show adult games.", errorCode = "ADULT_CONFIRMATION_REQUIRED" });
            }

            user.ShowAdultGames = dto.ShowAdultGames;
            var result = await _userManager.UpdateAsync(user);
            if (!result.Succeeded)
            {
                return BadRequest(new { message = "Couldn't save the setting. Try again." });
            }

            return Ok(new { showAdultGames = user.ShowAdultGames });
        }

        // ---- Helpers -----------------------------------------------------------------------------

        private async Task<object> DescribeAsync(ApplicationUser user, bool signedInWithTwoFactor) => new
        {
            id = user.Id,
            username = user.UserName,
            email = user.Email,
            displayName = user.DisplayName,
            bio = user.Bio,
            roles = await _userManager.GetRolesAsync(user),
            twoFactorEnabled = user.TwoFactorEnabled,
            signedInWithTwoFactor,
            // Lets the frontend explain why the admin area is closed.
            adminNeedsTwoFactor = _account.RequireAdminTwoFactor && !signedInWithTwoFactor,
            showAdultGames = user.ShowAdultGames,
        };

        private async Task TrySendConfirmationAsync(ApplicationUser user)
        {
            if (!TryStartCooldown(user.Id, "confirm"))
            {
                return;
            }

            try
            {
                var token = EncodeToken(await _userManager.GenerateEmailConfirmationTokenAsync(user));
                var link = _account.Link("/confirm-email", new Dictionary<string, string> { ["uid"] = user.Id, ["code"] = token });
                await _emailSender.SendConfirmationLinkAsync(user, user.Email!, link);
            }
            catch (Exception ex)
            {
                // The account exists either way; the user can ask for a new link.
                _logger.LogError(ex, "Couldn't send the confirmation email for user {UserId}", user.Id);
            }
        }

        private bool TryStartCooldown(string userId, string kind)
        {
            var key = $"account-email:{kind}:{userId}";
            if (_cache.TryGetValue(key, out _))
            {
                return false;
            }
            _cache.Set(key, true, EmailCooldown);
            return true;
        }

        private static bool IsSuspended(ApplicationUser user) =>
            user.LockoutEnd.HasValue && user.LockoutEnd.Value > DateTimeOffset.UtcNow.AddYears(1);

        // Suspension (admin area) locks the account until the end of time; failed
        // sign-ins lock it for a few minutes (Identity lockout settings).
        private static string LockedOutMessage(ApplicationUser user) => IsSuspended(user)
            ? "This account is suspended. Contact the SavePoint admins if you think this is a mistake."
            : "Too many failed sign-ins. Wait a few minutes, then try again.";

        /// <summary>Authenticator codes: digits only, people often type them as "123 456".</summary>
        internal static string NormalizeCode(string code) => code.Replace(" ", string.Empty).Replace("-", string.Empty).Trim();

        /// <summary>Recovery codes are stored as shown (upper case, with the dash); only drop spaces.</summary>
        internal static string NormalizeRecoveryCode(string code) => code.Replace(" ", string.Empty).Trim().ToUpperInvariant();

        private static string EncodeToken(string token) => WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));

        private static string? DecodeToken(string code)
        {
            try
            {
                return Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(code));
            }
            catch (FormatException)
            {
                return null;
            }
        }
    }
}
