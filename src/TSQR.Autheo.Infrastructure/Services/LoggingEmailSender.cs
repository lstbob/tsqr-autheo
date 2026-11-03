using Microsoft.Extensions.Logging;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Infrastructure.Options;

namespace TSQR.Autheo.Infrastructure.Services;

/// <summary>
/// Development-only delivery adapter. The raw token is written to the log only
/// when <see cref="EmailOptions.LogResetToken"/> is explicitly enabled.
/// </summary>
public sealed class LoggingEmailSender(
    EmailOptions options,
    ILogger<LoggingEmailSender> logger) : IEmailSender
{
    public Task SendPasswordResetAsync(
        string email,
        string token,
        DateTime expiresAt,
        CancellationToken ct = default)
    {
        if (!options.LogResetToken)
        {
            logger.LogError(
                "Email delivery is not configured. Set Email:SmtpHost or enable " +
                "Email:LogResetToken for local development.");
            return Task.CompletedTask;
        }

        logger.LogWarning(
            "Password reset for {Email}. Expires at {ExpiresAt:O}. Reset URL: {ResetUrl}",
            email,
            expiresAt,
            BuildResetUrl(token));

        return Task.CompletedTask;
    }

    private string BuildResetUrl(string token)
    {
        if (string.IsNullOrWhiteSpace(options.PasswordResetUrl))
            return $"token={token}";

        var separator = options.PasswordResetUrl.Contains('?') ? '&' : '?';
        return $"{options.PasswordResetUrl}{separator}token={Uri.EscapeDataString(token)}";
    }
}
