using System.Security.Cryptography;
using System.Text;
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
    IPasswordHasher passwordHasher)
    : IInteractor<ResetPasswordCommand, Result>
{
    public async Task<Result> ExecuteAsync(ResetPasswordCommand command, CancellationToken ct = default)
    {
        var tokenHash = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(command.Token)));
        var resetToken = await tokenRepo.GetByTokenHashAsync(tokenHash, ct);

        if (resetToken is null || !resetToken.IsValid)
            return new ValidationError(nameof(command.Token), "Invalid or expired reset token.");

        var user = await userRepo.GetByIdAsync(new UserId(resetToken.UserId), ct);
        if (user is null)
            return new NotFoundError("User", "User not found.");

        var newHash = passwordHasher.Hash(command.NewPassword);
        user.ChangePassword(newHash);
        userRepo.Update(user);

        resetToken.MarkAsUsed();
        await tokenRepo.UpdateAsync(resetToken, ct);

        return Result.Success();
    }
}
