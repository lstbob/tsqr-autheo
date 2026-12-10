using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Domain;
using TSQR.Common.Errors;
using TSQR.Common.Interactors;
using TSQR.Common.Results;

namespace TSQR.Autheo.Application.Commands;

public sealed class ChangePasswordHandler(
    IUserRepository userRepo,
    IRefreshTokenRepository refreshRepo,
    IPasswordHasher hasher,
    IUnitOfWork uow,
    ILoginAttemptTracker? attempts = null) : IInteractor<ChangePasswordCommand, Result>
{
    public async Task<Result> ExecuteAsync(ChangePasswordCommand cmd, CancellationToken ct = default)
    {
        var policy = PasswordPolicy.Validate(cmd.NewPassword, "NewPassword");
        if (policy.IsFailure)
            return policy.Error;

        var user = await userRepo.GetByIdAsync(new UserId(cmd.UserId), ct);
        if (user is null)
            return new NotFoundError("UserNotFound", "User not found.");

        var attemptKey = "change-password:" + user.Id.Value;
        if (attempts is not null && !attempts.TryBeginAttempt(attemptKey))
            return new ValidationError("CurrentPassword", "Too many failed attempts. Try again later.");

        if (!hasher.Verify(cmd.CurrentPassword, user.PasswordHash))
            return new ValidationError("CurrentPassword", "Current password is incorrect.");

        attempts?.Reset(attemptKey);

        var changeResult = user.ChangePassword(hasher.Hash(cmd.NewPassword));
        if (changeResult.IsFailure)
            return changeResult.Error;

        await userRepo.UpdateAsync(user, ct);
        await refreshRepo.RevokeAllForUserAsync(user.Id, cmd.ClientIp ?? "unknown", ct);
        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}