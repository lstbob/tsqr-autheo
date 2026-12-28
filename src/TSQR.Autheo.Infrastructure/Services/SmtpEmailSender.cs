using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Infrastructure.Options;

namespace TSQR.Autheo.Infrastructure.Services;

/// <summary>
/// SMTP delivery adapter used when <see cref="EmailOptions.SmtpHost"/> is
/// configured. The raw token is contained only in the password link.
/// </summary>
public sealed class SmtpEmailSender(
    IOptions<EmailOptions> options,
    ILogger<SmtpEmailSender> logger) : IEmailSender
{
    private readonly EmailOptions _options = options.Value;

    public Task SendPasswordResetAsync(
        string email,
        string token,
        DateTime expiresAt,
        CancellationToken ct = default) =>
        SendAsync(
            email,
            "Reset your TownsSquare password",
            $"""
            A password reset was requested for your TownsSquare account.

            Reset your password using this link/code:

            {BuildResetUrl(token)}

            This request expires at {expiresAt:u}. If you did not request this
            reset, you can ignore this message.
            """,
            "Password reset",
            ct);

    public Task SendRegistrationLinkAsync(
        string email,
        string token,
        DateTime expiresAt,
        CancellationToken ct = default) =>
        SendAsync(
            email,
            "Finish your TownsSquare registration",
            $"""
            Welcome to TownsSquare.

            Confirm your email address and set your password using this link/code:

            {BuildResetUrl(token)}

            This link expires at {expiresAt:u}. If you did not register, you can
            ignore this message.
            """,
            "Registration",
            ct);

    public Task SendAccountExistsAsync(string email, CancellationToken ct = default) =>
        SendAsync(
            email,
            "You already have a TownsSquare account",
            """
            Someone tried to register a TownsSquare account with this email address,
            but it already has an account.

            If it was you, sign in with your password. If you forgot the password,
            choose "Forgot it?" on the sign-in page. If it was not you, you can
            ignore this message.
            """,
            "Account exists",
            ct);

    private async Task SendAsync(string email, string subject, string body, string kind, CancellationToken ct)
    {
        using var message = new MailMessage
        {
            From = new MailAddress(_options.FromAddress, _options.FromName),
            Subject = subject,
            Body = body,
            IsBodyHtml = false,
        };
        message.To.Add(email);

        using var client = new SmtpClient(_options.SmtpHost, _options.SmtpPort)
        {
            EnableSsl = _options.SmtpUseSsl,
        };

        if (!string.IsNullOrWhiteSpace(_options.SmtpUserName))
        {
            client.Credentials = new NetworkCredential(
                _options.SmtpUserName, _options.SmtpPassword);
        }

        try
        {
            await client.SendMailAsync(message, ct);
            logger.LogInformation("{Kind} email sent.", kind);
        }
        catch (Exception ex)
        {
            logger.LogError(
                "Could not send {Kind} email. {Error} {Status} {Cause}",
                kind,
                ex.GetType().Name,
                (ex as SmtpException)?.StatusCode,
                ex.InnerException?.GetType().Name);
            throw;
        }
    }

    private string BuildResetUrl(string token)
    {
        if (string.IsNullOrWhiteSpace(_options.PasswordResetUrl))
            return token;

        var separator = _options.PasswordResetUrl.Contains('?') ? '&' : '?';
        return $"{_options.PasswordResetUrl}{separator}token={Uri.EscapeDataString(token)}";
    }
}
