namespace TSQR.Autheo.Application.Services;

/// <summary>
/// Out-of-band delivery port for account messages. The raw token must
/// never be returned by an HTTP endpoint.
/// </summary>
public interface IEmailSender
{
    Task SendPasswordResetAsync(
        string email,
        string token,
        DateTime expiresAt,
        CancellationToken ct = default);

    Task SendRegistrationLinkAsync(
        string email,
        string token,
        DateTime expiresAt,
        CancellationToken ct = default);

    Task SendAccountExistsAsync(string email, CancellationToken ct = default);
}
