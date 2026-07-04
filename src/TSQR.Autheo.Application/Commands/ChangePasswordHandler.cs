using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Domain;
using TSQR.Common.Errors;
using TSQR.Common.Interactors;
using TSQR.Common.Results;

namespace TSQR.Autheo.Application.Commands;

public sealed class ChangePasswordHandler(
    IUserRepository userRepo,
    IPasswordHasher hasher,
    IUnitOfWork uow) : IInteractor<ChangePasswordCommand, Result>
{
    public async Task<Result> ExecuteAsync(ChangePasswordCommand cmd, CancellationToken ct = default)
    {
        if (cmd.NewPassword.Length < 6)
            return new ValidationError("NewPassword", "New password must be at least 6 characters.");

        var user = await userRepo.GetByIdAsync(new UserId(cmd.UserId), ct);
        if (user is null)
            return new NotFoundError("UserNotFound", "User not found.");

        if (!hasher.Verify(cmd.CurrentPassword, user.PasswordHash))
            return new ValidationError("CurrentPassword", "Current password is incorrect.");

        user.ChangePassword(hasher.Hash(cmd.NewPassword));
        userRepo.Update(user);
        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}