namespace TSQR.Autheo.Application.Services;

/// <summary>
/// Out-of-band delivery port for password-reset messages. The raw token must
/// never be returned by an HTTP endpoint.
/// </summary>
public interface IEmailSender
{
    Task SendPasswordResetAsync(
        string email,
        string token,
        DateTime expiresAt,
        CancellationToken ct = default);
}
