using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SavePoint.BusinessLogic.Services;
using SavePoint.Common.Dtos.Users;
using SavePoint.Entities.Users;
using SavePoint.Host.Configuration;

namespace SavePoint.Host.Controllers
{
    /// <summary>
    /// Two-step sign-in with an authenticator app (TOTP) for the signed-in user. Any account can use it;
    /// admin accounts need it for the admin area.
    /// </summary>
    [ApiController]
    [Route("api/auth/2fa")]
    [Authorize]
    public class TwoFactorController : ControllerBase
    {
        private const int RecoveryCodeCount = 10;
        private const string Issuer = "SavePoint";

        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly AccountOptions _account;

        public TwoFactorController(UserManager<ApplicationUser> userManager, SignInManager<ApplicationUser> signInManager, AccountOptions account)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _account = account;
        }

        [HttpGet]
        public async Task<ActionResult<TwoFactorStatusDto>> GetStatus()
        {
            var user = await CurrentUserAsync();
            return new TwoFactorStatusDto
            {
                Enabled = user.TwoFactorEnabled,
                RecoveryCodesLeft = user.TwoFactorEnabled ? await _userManager.CountRecoveryCodesAsync(user) : 0,
                SignedInWithTwoFactor = User.SignedInWithTwoFactor(),
            };
        }

        /// <summary>Step 1: a fresh key for the authenticator app. Nothing is switched on until <see cref="Enable"/>.</summary>
        [HttpPost("authenticator")]
        [EnableRateLimiting(HostingConfiguration.AuthRateLimitPolicy)]
        public async Task<ActionResult<AuthenticatorSetupDto>> StartSetup()
        {
            var user = await CurrentUserAsync();
            if (user.TwoFactorEnabled)
            {
                return BadRequest(new { message = "Two-step sign-in is already on. Turn it off first to move it to another app." });
            }

            // A new key changes the security stamp; refresh this session's cookie so it stays valid.
            await _userManager.ResetAuthenticatorKeyAsync(user);
            await _signInManager.RefreshSignInAsync(user);

            var key = await _userManager.GetAuthenticatorKeyAsync(user) ?? string.Empty;
            var label = Uri.EscapeDataString($"{Issuer}:{user.UserName}");
            return new AuthenticatorSetupDto
            {
                SharedKey = FormatKey(key),
                AuthenticatorUri = $"otpauth://totp/{label}?secret={key}&issuer={Issuer}&digits=6",
            };
        }

        /// <summary>Step 2: the first code from the app proves it is set up; returns the recovery codes (shown once).</summary>
        [HttpPost("enable")]
        [EnableRateLimiting(HostingConfiguration.AuthRateLimitPolicy)]
        public async Task<ActionResult<RecoveryCodesDto>> Enable([FromBody] AuthenticatorCodeDto dto)
        {
            var user = await CurrentUserAsync();
            if (user.TwoFactorEnabled)
            {
                return BadRequest(new { message = "Two-step sign-in is already on." });
            }
            if (!await VerifyAsync(user, dto.Code))
            {
                return BadRequest(new { message = "That code isn't right. Check the time on your phone and try the newest code." });
            }

            await _userManager.SetTwoFactorEnabledAsync(user, true);
            var codes = await _userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodeCount) ?? Enumerable.Empty<string>();

            // The code just proved the second factor, so this session counts as a two-factor sign-in
            // (no need to sign out and in again to reach the admin area).
            await ReSignInAsync(user, withTwoFactor: true);

            return new RecoveryCodesDto { RecoveryCodes = codes.ToList() };
        }

        [HttpPost("disable")]
        [EnableRateLimiting(HostingConfiguration.AuthRateLimitPolicy)]
        public async Task<IActionResult> Disable([FromBody] AuthenticatorCodeDto dto)
        {
            var user = await CurrentUserAsync();
            if (!user.TwoFactorEnabled)
            {
                return Ok(new { message = "Two-step sign-in is already off." });
            }
            if (_account.RequireAdminTwoFactor && await _userManager.IsInRoleAsync(user, AdminService.AdminRole))
            {
                return BadRequest(new { message = "Admin accounts must keep two-step sign-in on." });
            }
            if (!await VerifyAsync(user, dto.Code))
            {
                return BadRequest(new { message = "That code isn't right." });
            }

            await _userManager.SetTwoFactorEnabledAsync(user, false);
            await _userManager.ResetAuthenticatorKeyAsync(user); // the old app entry stops working
            await ReSignInAsync(user, withTwoFactor: false);

            return Ok(new { message = "Two-step sign-in is off." });
        }

        [HttpPost("recovery-codes")]
        [EnableRateLimiting(HostingConfiguration.AuthRateLimitPolicy)]
        public async Task<ActionResult<RecoveryCodesDto>> RegenerateRecoveryCodes([FromBody] AuthenticatorCodeDto dto)
        {
            var user = await CurrentUserAsync();
            if (!user.TwoFactorEnabled)
            {
                return BadRequest(new { message = "Turn on two-step sign-in first." });
            }
            if (!await VerifyAsync(user, dto.Code))
            {
                return BadRequest(new { message = "That code isn't right." });
            }

            var codes = await _userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodeCount) ?? Enumerable.Empty<string>();
            return new RecoveryCodesDto { RecoveryCodes = codes.ToList() };
        }

        private async Task<ApplicationUser> CurrentUserAsync() =>
            await _userManager.GetUserAsync(User) ?? throw new UnauthorizedAccessException();

        private Task<bool> VerifyAsync(ApplicationUser user, string code) =>
            _userManager.VerifyTwoFactorTokenAsync(user, _userManager.Options.Tokens.AuthenticatorTokenProvider, AuthController.NormalizeCode(code));

        /// <summary>New sign-in cookie for the same session (keeps "keep me signed in"), with or without the two-factor mark.</summary>
        private async Task ReSignInAsync(ApplicationUser user, bool withTwoFactor)
        {
            var current = await HttpContext.AuthenticateAsync(IdentityConstants.ApplicationScheme);
            var properties = current.Properties ?? new AuthenticationProperties();
            var claims = withTwoFactor
                ? new[] { new Claim(IdentityConfiguration.AmrClaim, IdentityConfiguration.MfaValue) }
                : new[] { new Claim(IdentityConfiguration.AmrClaim, "pwd") };
            await _signInManager.SignInWithClaimsAsync(user, properties, claims);
        }

        private static string FormatKey(string key)
        {
            var result = new StringBuilder();
            for (var i = 0; i < key.Length; i += 4)
            {
                if (i > 0) result.Append(' ');
                result.Append(key.AsSpan(i, Math.Min(4, key.Length - i)));
            }
            return result.ToString().ToLowerInvariant();
        }
    }
}
