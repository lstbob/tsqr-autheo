using TSQR.Autheo.Domain;

namespace TSQR.Autheo.Application.Services;

/// <summary>
/// Sends the account emails. A delivery failure stays hidden from the caller,
/// so the HTTP response does not tell if an address has an account.
/// </summary>
public sealed class AccountEmails(
    IPasswordResetTokenRepository tokenRepo,
    IEmailSender emailSender,
    IUnitOfWork uow)
{
    private static readonly TimeSpan ResetLinkLifetime = TimeSpan.FromHours(1);

    public async Task SendPasswordLinkAsync(User user, CancellationToken ct = default)
    {
        var (token, link) = await StoreLinkAsync(
            user,
            user.IsEmailConfirmed ? DateTime.UtcNow.Add(ResetLinkLifetime) : user.RegistrationExpiresAt,
            ct);
        await uow.SaveChangesAsync(ct);

        await DeliverAsync(
            user.IsEmailConfirmed
                ? () => emailSender.SendPasswordResetAsync(user.Email, token, link.ExpiresAt, ct)
                : () => emailSender.SendRegistrationLinkAsync(user.Email, token, link.ExpiresAt, ct),
            ct);
    }

    /// <summary>
    /// Stores and sends the registration link without committing and without
    /// hiding a send failure, so the caller's transaction rolls back and the broker delivers again.
    /// The thrown exception carries no sender detail, because the sender's message can hold the address.
    /// </summary>
    public async Task SendRegistrationLinkInTransactionAsync(User user, CancellationToken ct = default)
    {
        var (token, link) = await StoreLinkAsync(user, user.RegistrationExpiresAt, ct);
        try
        {
            await emailSender.SendRegistrationLinkAsync(user.Email, token, link.ExpiresAt, ct);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            throw new InvalidOperationException("The registration link could not be sent.");
        }
    }

    private async Task<(string Token, PasswordResetToken Link)> StoreLinkAsync(
        User user, DateTime expiresAt, CancellationToken ct)
    {
        await tokenRepo.RevokeAllForUserAsync(user.Id.Value, ct);

        var token = PasswordResetTokenSecret.Create();
        var link = PasswordResetToken.Create(user.Id.Value, PasswordResetTokenSecret.Hash(token), expiresAt);

        await tokenRepo.AddAsync(link, ct);
        return (token, link);
    }

    public Task SendAccountExistsAsync(User user, CancellationToken ct = default) =>
        DeliverAsync(() => emailSender.SendAccountExistsAsync(user.Email, ct), ct);

    private static async Task DeliverAsync(Func<Task> send, CancellationToken ct)
    {
        try
        {
            await send();
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            // The sender logs the failure.
        }
    }
}
