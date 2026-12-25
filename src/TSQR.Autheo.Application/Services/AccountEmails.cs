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
        await tokenRepo.RevokeAllForUserAsync(user.Id.Value, ct);

        var token = PasswordResetTokenSecret.Create();
        var link = PasswordResetToken.Create(
            user.Id.Value,
            PasswordResetTokenSecret.Hash(token),
            user.IsEmailConfirmed ? DateTime.UtcNow.Add(ResetLinkLifetime) : user.RegistrationExpiresAt);

        await tokenRepo.AddAsync(link, ct);
        await uow.SaveChangesAsync(ct);

        await DeliverAsync(
            user.IsEmailConfirmed
                ? () => emailSender.SendPasswordResetAsync(user.Email, token, link.ExpiresAt, ct)
                : () => emailSender.SendRegistrationLinkAsync(user.Email, token, link.ExpiresAt, ct),
            ct);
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
