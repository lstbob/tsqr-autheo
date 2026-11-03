using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Domain;
using TSQR.Common.Interactors;
using TSQR.Common.Results;

namespace TSQR.Autheo.Application.Commands;

public record ForgotPasswordCommand(string Email);

public sealed class ForgotPasswordHandler(
    IUserRepository userRepo,
    IPasswordResetTokenRepository tokenRepo,
    IEmailSender emailSender,
    IUnitOfWork uow)
    : IInteractor<ForgotPasswordCommand, Result>
{
    public async Task<Result> ExecuteAsync(ForgotPasswordCommand command, CancellationToken ct = default)
    {
        var email = (command.Email ?? "").Trim().ToLowerInvariant();
        if (email.Length == 0)
            return Result.Success();

        var user = await userRepo.GetByEmailAsync(email, ct);

        // Keep the endpoint response identical for unknown addresses so it
        // cannot be used for account enumeration.
        if (user is null)
            return Result.Success();

        await tokenRepo.RevokeAllForUserAsync(user.Id.Value, ct);

        var token = PasswordResetTokenSecret.Create();
        var resetToken = PasswordResetToken.Create(
            user.Id.Value,
            PasswordResetTokenSecret.Hash(token),
            DateTime.UtcNow.AddHours(1));

        await tokenRepo.AddAsync(resetToken, ct);
        await uow.SaveChangesAsync(ct);

        try
        {
            await emailSender.SendPasswordResetAsync(
                user.Email, token, resetToken.ExpiresAt, ct);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            // Delivery failure must not turn a valid account into a different
            // HTTP response than an unknown one. The sender logs the failure.
        }

        return Result.Success();
    }
}
