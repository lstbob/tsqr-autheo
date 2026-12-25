using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Domain;
using TSQR.Common.Interactors;
using TSQR.Common.Results;

namespace TSQR.Autheo.Application.Commands;

public sealed class RegisterHandler(
    IUserRepository userRepo,
    AccountEmails emails) : IInteractor<RegisterCommand, Result>
{
    public async Task<Result> ExecuteAsync(RegisterCommand cmd, CancellationToken ct = default)
    {
        var registration = User.Register(new UserId(Guid.NewGuid()), cmd.Email, cmd.FullName);
        if (registration.IsFailure)
            return registration.Error;

        var user = registration.Value;
        var existing = await userRepo.GetByEmailAsync(user.Email, ct);

        if (existing is not null && !existing.IsRegistrationExpired(DateTime.UtcNow))
        {
            if (existing.IsEmailConfirmed)
                await emails.SendAccountExistsAsync(existing, ct);
            else
                await emails.SendPasswordLinkAsync(existing, ct);
            return Result.Success();
        }

        // If a parallel registration takes the address first, that request sends the email.
        if (existing is not null && !await userRepo.TryDeleteAsync(existing, ct))
            return Result.Success();
        if (!await userRepo.TryAddAsync(user, ct))
            return Result.Success();

        await emails.SendPasswordLinkAsync(user, ct);
        return Result.Success();
    }
}
