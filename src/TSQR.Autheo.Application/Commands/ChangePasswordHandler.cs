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
    IUnitOfWork uow) : IInteractor<ChangePasswordCommand, Result>
{
    public async Task<Result> ExecuteAsync(ChangePasswordCommand cmd, CancellationToken ct = default)
    {
        var policy = PasswordPolicy.Validate(cmd.NewPassword, "NewPassword");
        if (policy.IsFailure)
            return policy.Error;

        var user = await userRepo.GetByIdAsync(new UserId(cmd.UserId), ct);
        if (user is null)
            return new NotFoundError("UserNotFound", "User not found.");

        if (!hasher.Verify(cmd.CurrentPassword, user.PasswordHash))
            return new ValidationError("CurrentPassword", "Current password is incorrect.");

        var changeResult = user.ChangePassword(hasher.Hash(cmd.NewPassword));
        if (changeResult.IsFailure)
            return changeResult.Error;

        await userRepo.UpdateAsync(user, ct);
        await refreshRepo.RevokeAllForUserAsync(user.Id, cmd.ClientIp ?? "unknown", ct);
        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}