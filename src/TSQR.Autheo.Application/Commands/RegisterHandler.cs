using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Domain;
using TSQR.Common.Errors;
using TSQR.Common.Interactors;
using TSQR.Common.Results;

namespace TSQR.Autheo.Application.Commands;

public sealed record RegisteredUser(Guid Id, string Email, string FullName, string Role, Guid? MemberId);

public sealed class RegisterHandler(
    IUserRepository userRepo,
    IPasswordHasher hasher,
    IUnitOfWork uow) : IInteractor<RegisterCommand, Result<RegisteredUser>>
{
    public async Task<Result<RegisteredUser>> ExecuteAsync(RegisterCommand cmd, CancellationToken ct = default)
    {
        var email = (cmd.Email ?? "").Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(cmd.Password))
            return new ValidationError("Credentials", "Email and password are required.");
        if (cmd.Password.Length < 6)
            return new ValidationError("Password", "Password must be at least 6 characters.");
        if (string.IsNullOrWhiteSpace(cmd.FullName))
            return new ValidationError("FullName", "Full name is required.");

        if (await userRepo.GetByEmailAsync(email, ct) is not null)
            return new ValidationError("Email", "A user with this email already exists.");

        // Public registration can never choose its role. Elevation is an
        // admin-only operation; every self-registered account starts Regular.
        var createResult = User.Create(
            new UserId(Guid.NewGuid()),
            email,
            hasher.Hash(cmd.Password),
            cmd.FullName.Trim(),
            RoleName.Regular,
            cmd.MemberId);
        if (createResult.IsFailure)
            return createResult.Error;

        var user = createResult.Value;
        await userRepo.AddAsync(user, ct);
        await uow.SaveChangesAsync(ct);

        return new RegisteredUser(user.Id.Value, user.Email, user.FullName, user.Role.ToClaimValue(), user.MemberId);
    }
}