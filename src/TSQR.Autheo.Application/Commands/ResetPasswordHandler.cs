using TSQR.Autheo.Application.IntegrationEvents;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Domain;
using TSQR.Common.Errors;
using TSQR.Common.Interactors;
using TSQR.Common.Messaging;
using TSQR.Common.Results;

namespace TSQR.Autheo.Application.Commands;

public record ResetPasswordCommand(string Token, string NewPassword, string? ClientIp = null);

public sealed class ResetPasswordHandler(
    IUserRepository userRepo,
    IPasswordResetTokenRepository tokenRepo,
    IRefreshTokenRepository refreshRepo,
    IPasswordHasher passwordHasher,
    IUnitOfWork uow,
    ICrossDomainEventBus bus,
    TimeProvider timeProvider)
    : IInteractor<ResetPasswordCommand, Result>
{
    public async Task<Result> ExecuteAsync(ResetPasswordCommand command, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(command.Token))
            return new ValidationError("Token", "Reset token is required.");
        var policy = PasswordPolicy.Validate(command.NewPassword, "NewPassword");
        if (policy.IsFailure)
            return policy.Error;

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var tokenHash = PasswordResetTokenSecret.Hash(command.Token.Trim());
        var resetToken = await tokenRepo.GetByTokenHashAsync(tokenHash, ct);

        if (resetToken is null)
            return new ValidationError("Token", "Invalid or expired reset token.");
        var verifyResult = resetToken.Verify(now);
        if (verifyResult.IsFailure)
            return verifyResult.Error;

        var user = await userRepo.GetByIdAsync(new UserId(resetToken.UserId), ct);
        if (user is null)
            return new NotFoundError("User", "User not found.");

        var wasConfirmed = user.IsEmailConfirmed;
        var changeResult = user.SetPasswordFromEmailLink(passwordHasher.Hash(command.NewPassword));
        if (changeResult.IsFailure)
            return changeResult.Error;

        await userRepo.UpdateAsync(user, ct);
        if (!wasConfirmed)
            await bus.PublishAsync(
                AccountConfirmed.For(user.Id.Value, user.Email, user.FullName, now), ct);
        await refreshRepo.RevokeAllForUserAsync(user.Id, command.ClientIp ?? "unknown", ct);

        resetToken.MarkAsUsed();
        await tokenRepo.UpdateAsync(resetToken, ct);
        await uow.SaveChangesAsync(ct);

        return Result.Success();
    }
}
