using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Domain;
using TSQR.Common.Interactors;
using TSQR.Common.Results;

namespace TSQR.Autheo.Application.Commands;

public record ForgotPasswordCommand(string Email);

public sealed class ForgotPasswordHandler(
    IUserRepository userRepo,
    AccountEmails emails)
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
        if (user is null || user.IsRegistrationExpired(DateTime.UtcNow))
            return Result.Success();

        await emails.SendPasswordLinkAsync(user, ct);
        return Result.Success();
    }
}
