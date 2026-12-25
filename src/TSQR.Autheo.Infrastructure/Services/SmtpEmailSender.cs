using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Logging;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Infrastructure.Options;

namespace TSQR.Autheo.Infrastructure.Services;

/// <summary>
/// SMTP delivery adapter used when <see cref="EmailOptions.SmtpHost"/> is
/// configured. The raw token is contained only in the reset link.
/// </summary>
public sealed class SmtpEmailSender(
    EmailOptions options,
    ILogger<SmtpEmailSender> logger) : IEmailSender
{
    public async Task SendPasswordResetAsync(
        string email,
        string token,
        DateTime expiresAt,
        CancellationToken ct = default)
    {
        using var message = new MailMessage
        {
            From = new MailAddress(options.FromAddress, options.FromName),
            Subject = "Reset your TownsSquare password",
            Body = BuildBody(token, expiresAt),
            IsBodyHtml = false,
        };
        message.To.Add(email);

        using var client = new SmtpClient(options.SmtpHost, options.SmtpPort)
        {
            EnableSsl = options.SmtpUseSsl,
        };

        if (!string.IsNullOrWhiteSpace(options.SmtpUserName))
        {
            client.Credentials = new NetworkCredential(
                options.SmtpUserName, options.SmtpPassword);
        }

        try
        {
            await client.SendMailAsync(message);
            logger.LogInformation("Password reset email sent.");
        }
        catch (Exception ex)
        {
            logger.LogError(
                "Could not send password reset email. {Error} {Status} {Cause}",
                ex.GetType().Name,
                (ex as SmtpException)?.StatusCode,
                ex.InnerException?.GetType().Name);
            throw;
        }
    }

    private string BuildBody(string token, DateTime expiresAt)
    {
        var reset = BuildResetUrl(token);

        return $"""
            A password reset was requested for your TownsSquare account.

            Reset your password using this link/code:

            {reset}

            This request expires at {expiresAt:u}. If you did not request this
            reset, you can ignore this message.
            """;
    }

    private string BuildResetUrl(string token)
    {
        if (string.IsNullOrWhiteSpace(options.PasswordResetUrl))
            return token;

        var separator = options.PasswordResetUrl.Contains('?') ? '&' : '?';
        return $"{options.PasswordResetUrl}{separator}token={Uri.EscapeDataString(token)}";
    }
}
