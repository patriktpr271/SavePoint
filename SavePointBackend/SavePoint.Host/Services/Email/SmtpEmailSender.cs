using System.Net;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using MimeKit;
using SavePoint.Entities.Users;

namespace SavePoint.Host.Services.Email
{
    /// <summary>
    /// Sends the account emails (confirm address, reset password) through an SMTP relay such as Brevo.
    /// </summary>
    public class SmtpEmailSender : IEmailSender<ApplicationUser>
    {
        private static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(15);

        private readonly EmailOptions _options;
        private readonly ILogger<SmtpEmailSender> _logger;

        public SmtpEmailSender(IOptions<EmailOptions> options, ILogger<SmtpEmailSender> logger)
        {
            _options = options.Value;
            _logger = logger;
        }

        public Task SendConfirmationLinkAsync(ApplicationUser user, string email, string confirmationLink) =>
            SendAsync(email, user.DisplayName, "Confirm your SavePoint email address",
                "Thanks for signing up for SavePoint.",
                "Confirm your email address to finish creating your account:",
                confirmationLink, "Confirm email address",
                "The link works for 24 hours. If you didn't sign up, ignore this email and the account will be removed.");

        public Task SendPasswordResetLinkAsync(ApplicationUser user, string email, string resetLink) =>
            SendAsync(email, user.DisplayName, "Reset your SavePoint password",
                "Someone asked to reset the password of your SavePoint account.",
                "Choose a new password here:",
                resetLink, "Choose a new password",
                "The link works for one hour. If it wasn't you, ignore this email: your password stays the same.");

        // Not used: SavePoint sends reset links, not codes.
        public Task SendPasswordResetCodeAsync(ApplicationUser user, string email, string resetCode) =>
            throw new NotSupportedException("SavePoint sends password reset links, not codes.");

        private async Task SendAsync(string to, string displayName, string subject, string greeting,
            string instruction, string link, string linkText, string footer)
        {
            var name = string.IsNullOrWhiteSpace(displayName) ? to : displayName;

            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(_options.FromName, _options.FromAddress));
            message.To.Add(new MailboxAddress(name, to));
            message.Subject = subject;

            var body = new BodyBuilder
            {
                TextBody = $"Hi {name},\n\n{greeting}\n{instruction}\n\n{link}\n\n{footer}\n\nSavePoint",
                HtmlBody = $"""
                    <p>Hi {WebUtility.HtmlEncode(name)},</p>
                    <p>{WebUtility.HtmlEncode(greeting)}<br>{WebUtility.HtmlEncode(instruction)}</p>
                    <p><a href="{WebUtility.HtmlEncode(link)}">{WebUtility.HtmlEncode(linkText)}</a></p>
                    <p style="color:#666">{WebUtility.HtmlEncode(footer)}</p>
                    <p>SavePoint</p>
                    """,
            };
            message.Body = body.ToMessageBody();

            using var timeout = new CancellationTokenSource(SendTimeout);
            using var client = new SmtpClient { Timeout = (int)SendTimeout.TotalMilliseconds };

            await client.ConnectAsync(_options.Host, _options.Port,
                _options.Port == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls, timeout.Token);
            if (!string.IsNullOrEmpty(_options.Username))
            {
                await client.AuthenticateAsync(_options.Username, _options.Password, timeout.Token);
            }
            await client.SendAsync(new MailKit.SendRequest(message), timeout.Token);
            await client.DisconnectAsync(true, timeout.Token);

            // The address is personal data and the link is a secret: log neither.
            _logger.LogInformation("Sent account email \"{Subject}\" to user {UserName}", subject, name);
        }
    }

    /// <summary>
    /// Used when no SMTP server is configured. In development it logs the links so the flows can be
    /// tried locally; elsewhere it logs only that nothing was sent (links are secrets).
    /// </summary>
    public class LoggingEmailSender : IEmailSender<ApplicationUser>
    {
        private readonly ILogger<LoggingEmailSender> _logger;
        private readonly bool _logLinks;

        public LoggingEmailSender(ILogger<LoggingEmailSender> logger, IHostEnvironment environment)
        {
            _logger = logger;
            _logLinks = environment.IsDevelopment();
        }

        public Task SendConfirmationLinkAsync(ApplicationUser user, string email, string confirmationLink) =>
            Log("confirmation", confirmationLink);

        public Task SendPasswordResetLinkAsync(ApplicationUser user, string email, string resetLink) =>
            Log("password reset", resetLink);

        public Task SendPasswordResetCodeAsync(ApplicationUser user, string email, string resetCode) =>
            Log("password reset code", resetCode);

        private Task Log(string kind, string secret)
        {
            if (_logLinks)
                _logger.LogInformation("Email not configured; {Kind} link: {Link}", kind, secret);
            else
                _logger.LogWarning("Email not configured; a {Kind} email was not sent", kind);
            return Task.CompletedTask;
        }
    }
}
