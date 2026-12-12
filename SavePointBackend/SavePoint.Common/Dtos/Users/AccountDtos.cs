using System.ComponentModel.DataAnnotations;

namespace SavePoint.Common.Dtos.Users
{
    /// <summary>The two values from the link in the confirmation email.</summary>
    public class ConfirmEmailDto
    {
        [Required, StringLength(450)]
        public string UserId { get; set; } = string.Empty;

        [Required, StringLength(2000)]
        public string Code { get; set; } = string.Empty;
    }

    /// <summary>For "send the confirmation email again" and "forgot password".</summary>
    public class EmailOnlyDto
    {
        [Required, EmailAddress, StringLength(256)]
        public string Email { get; set; } = string.Empty;
    }

    public class ResetPasswordDto
    {
        [Required, StringLength(450)]
        public string UserId { get; set; } = string.Empty;

        [Required, StringLength(2000)]
        public string Code { get; set; } = string.Empty;

        [Required, StringLength(100, MinimumLength = 8)]
        public string NewPassword { get; set; } = string.Empty;
    }

    /// <summary>Second sign-in step: a 6-digit authenticator code, or one of the recovery codes.</summary>
    public class TwoFactorLoginDto
    {
        [Required, StringLength(64)]
        public string Code { get; set; } = string.Empty;

        public bool IsRecoveryCode { get; set; }

        public bool RememberMe { get; set; }
    }

    /// <summary>An authenticator code, to switch two-factor on or off or make new recovery codes.</summary>
    public class AuthenticatorCodeDto
    {
        [Required, StringLength(16)]
        public string Code { get; set; } = string.Empty;
    }

    public class TwoFactorStatusDto
    {
        public bool Enabled { get; set; }
        public int RecoveryCodesLeft { get; set; }
        /// <summary>The current sign-in used two-factor (needed for the admin area).</summary>
        public bool SignedInWithTwoFactor { get; set; }
    }

    public class AuthenticatorSetupDto
    {
        /// <summary>The key to type into an authenticator app, in groups of four.</summary>
        public string SharedKey { get; set; } = string.Empty;
        /// <summary>otpauth:// address for the QR code.</summary>
        public string AuthenticatorUri { get; set; } = string.Empty;
    }

    public class RecoveryCodesDto
    {
        public List<string> RecoveryCodes { get; set; } = new();
    }

    public class ContentSettingsDto
    {
        /// <summary>Show adult games in listings, search and other users' lists.</summary>
        public bool ShowAdultGames { get; set; }

        /// <summary>The user confirmed being 18 or older. Required to turn adult games on.</summary>
        public bool ConfirmAdult { get; set; }
    }
}
