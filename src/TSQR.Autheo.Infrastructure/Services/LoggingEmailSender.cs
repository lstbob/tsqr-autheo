using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Infrastructure.Options;

namespace TSQR.Autheo.Infrastructure.Services;

/// <summary>
/// Development-only delivery adapter. The raw token is written to the log only
/// when <see cref="EmailOptions.LogResetToken"/> is explicitly enabled.
/// </summary>
public sealed class LoggingEmailSender(
    IOptions<EmailOptions> options,
    ILogger<LoggingEmailSender> logger) : IEmailSender
{
    private readonly EmailOptions _options = options.Value;

    public Task SendPasswordResetAsync(
        string email,
        string token,
        DateTime expiresAt,
        CancellationToken ct = default) =>
        LogLink("Password reset", token, expiresAt);

    public Task SendRegistrationLinkAsync(
        string email,
        string token,
        DateTime expiresAt,
        CancellationToken ct = default) =>
        LogLink("Registration", token, expiresAt);

    public Task SendAccountExistsAsync(string email, CancellationToken ct = default)
    {
        if (!_options.LogResetToken)
            LogNotConfigured();
        else
            logger.LogWarning("Registration requested for an address that has an account.");

        return Task.CompletedTask;
    }

    private Task LogLink(string kind, string token, DateTime expiresAt)
    {
        if (!_options.LogResetToken)
            LogNotConfigured();
        else
            logger.LogWarning(
                "{Kind} requested. Expires at {ExpiresAt:O}. URL: {ResetUrl}",
                kind,
                expiresAt,
                BuildResetUrl(token));

        return Task.CompletedTask;
    }

    private void LogNotConfigured() =>
        logger.LogError(
            "Email delivery is not configured. Set Email:SmtpHost or enable " +
            "Email:LogResetToken for local development.");

    private string BuildResetUrl(string token)
    {
        if (string.IsNullOrWhiteSpace(_options.PasswordResetUrl))
            return $"token={token}";

        var separator = _options.PasswordResetUrl.Contains('?') ? '&' : '?';
        return $"{_options.PasswordResetUrl}{separator}token={Uri.EscapeDataString(token)}";
    }
}
