namespace SavePoint.Host.Services.Email
{
    /// <summary>
    /// SMTP settings (section "Email"). Brevo's relay: host smtp-relay.brevo.com, port 587 (STARTTLS),
    /// user = the Brevo SMTP login, password = an SMTP key, FromAddress = a sender verified in Brevo.
    /// When Host is empty no email is sent and sign-up doesn't require confirmation.
    /// </summary>
    public class EmailOptions
    {
        public const string SectionName = "Email";

        public string Host { get; set; } = string.Empty;
        public int Port { get; set; } = 587;
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public string FromAddress { get; set; } = string.Empty;
        public string FromName { get; set; } = "SavePoint";

        public bool IsConfigured => !string.IsNullOrWhiteSpace(Host) && !string.IsNullOrWhiteSpace(FromAddress);
    }
}
