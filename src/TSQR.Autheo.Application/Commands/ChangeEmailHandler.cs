using System.Net.Mail;
using TSQR.Autheo.Domain;
using TSQR.Common.Errors;
using TSQR.Common.Interactors;
using TSQR.Common.Results;

namespace TSQR.Autheo.Application.Commands;

public sealed class ChangeEmailHandler(
    IUserRepository userRepo,
    IPasswordResetTokenRepository resetTokens,
    IUnitOfWork uow) : IInteractor<ChangeEmailCommand, Result>
{
    public async Task<Result> ExecuteAsync(ChangeEmailCommand cmd, CancellationToken ct = default)
    {
        var email = (cmd.NewEmail ?? "").Trim().ToLowerInvariant();
        if (email.Length == 0 || email.Length > 200 || !MailAddress.TryCreate(email, out _))
            return new ValidationError("NewEmail", "A valid email address is required.");

        var user = await userRepo.GetByIdAsync(new UserId(cmd.UserId), ct);
        if (user is null)
            return new NotFoundError("UserNotFound", "User not found.");

        var existing = await userRepo.GetByEmailAsync(email, ct);
        if (existing is not null && existing.Id.Value != user.Id.Value)
        {
            var isFree = existing.IsRegistrationExpired(DateTime.UtcNow)
                         && await userRepo.TryDeleteAsync(existing, ct);
            if (!isFree)
                return new ValidationError("Email", "That email address is already in use.");
        }

        var emailChanges = user.Email != email;
        var changeResult = user.ChangeEmail(email);
        if (changeResult.IsFailure)
            return changeResult.Error;

        if (emailChanges)
            await resetTokens.RevokeAllForUserAsync(user.Id.Value, ct);

        await userRepo.UpdateAsync(user, ct);
        await uow.SaveChangesAsync(ct);

        return Result.Success();
    }
}
