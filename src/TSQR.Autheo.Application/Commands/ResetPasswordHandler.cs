using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Domain;
using TSQR.Common.Errors;
using TSQR.Common.Interactors;
using TSQR.Common.Results;

namespace TSQR.Autheo.Application.Commands;

public record ResetPasswordCommand(string Token, string NewPassword);

public sealed class ResetPasswordHandler(
    IUserRepository userRepo,
    IPasswordResetTokenRepository tokenRepo,
    IPasswordHasher passwordHasher,
    IUnitOfWork uow)
    : IInteractor<ResetPasswordCommand, Result>
{
    public async Task<Result> ExecuteAsync(ResetPasswordCommand command, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(command.Token))
            return new ValidationError("Token", "Reset token is required.");
        if (string.IsNullOrWhiteSpace(command.NewPassword) || command.NewPassword.Length < 6)
            return new ValidationError("NewPassword", "Password must be at least 6 characters.");

        var tokenHash = PasswordResetTokenSecret.Hash(command.Token.Trim());
        var resetToken = await tokenRepo.GetByTokenHashAsync(tokenHash, ct);

        if (resetToken is null || !resetToken.IsValid)
            return new ValidationError("Token", "Invalid or expired reset token.");

        var user = await userRepo.GetByIdAsync(new UserId(resetToken.UserId), ct);
        if (user is null)
            return new NotFoundError("User", "User not found.");

        user.ChangePassword(passwordHasher.Hash(command.NewPassword));
        userRepo.Update(user);

        resetToken.MarkAsUsed();
        await tokenRepo.UpdateAsync(resetToken, ct);
        await uow.SaveChangesAsync(ct);

        return Result.Success();
    }
}
