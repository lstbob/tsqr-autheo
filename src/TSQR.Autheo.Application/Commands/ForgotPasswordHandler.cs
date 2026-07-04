using System.Security.Cryptography;
using System.Text;
using TSQR.Autheo.Domain;
using TSQR.Common.Interactors;
using TSQR.Common.Results;

namespace TSQR.Autheo.Application.Commands;

public record ForgotPasswordCommand(string Email);

public sealed class ForgotPasswordHandler(
    IUserRepository userRepo,
    IPasswordResetTokenRepository tokenRepo)
    : IInteractor<ForgotPasswordCommand, Result>
{
    public async Task<Result> ExecuteAsync(ForgotPasswordCommand command, CancellationToken ct = default)
    {
        var user = await userRepo.GetByEmailAsync(command.Email, ct);
        if (user is null)
            return Result.Success();

        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var tokenHash = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

        var resetToken = PasswordResetToken.Create(user.Id.Value, tokenHash, DateTime.UtcNow.AddHours(1));
        await tokenRepo.AddAsync(resetToken, ct);

        return Result.Success();
    }
}
