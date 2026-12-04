using System.Security.Cryptography;
using System.Text;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Domain;
using TSQR.Common.Errors;
using TSQR.Common.Interactors;
using TSQR.Common.Results;

namespace TSQR.Autheo.Application.Commands;

public sealed class LoginHandler(
    IUserRepository userRepo,
    IRefreshTokenRepository refreshRepo,
    IPasswordHasher hasher,
    ILoginAttemptTracker attempts,
    IJwtTokenService jwt,
    ICommunityResolver communityResolver,
    IUnitOfWork uow) : IInteractor<LoginCommand, Result<AuthTokenResponse>>
{
    public async Task<Result<AuthTokenResponse>> ExecuteAsync(LoginCommand cmd, CancellationToken ct = default)
    {
        var email = (cmd.Email ?? "").Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(cmd.Password))
            return new ValidationError("Credentials", "Email and password are required.");

        if (attempts.IsLockedOut(email))
            return new ValidationError("AccountLocked", "Too many failed sign-in attempts. Try again later.");

        var user = await userRepo.GetByEmailAsync(email, ct);
        var passwordMatches = hasher.Verify(cmd.Password, user?.PasswordHash ?? hasher.DummyHash);
        if (user is null || !user.IsActive || !passwordMatches)
        {
            attempts.RecordFailure(email);
            return new ValidationError("Credentials", "Invalid email or password.");
        }

        attempts.Reset(email);

        if (hasher.NeedsRehash(user.PasswordHash))
        {
            var rehash = user.ChangePassword(hasher.Hash(cmd.Password));
            if (rehash.IsFailure)
                return rehash.Error;
        }

        user.RecordLogin(DateTime.UtcNow);
        await userRepo.UpdateAsync(user, ct);

        var communityId = await communityResolver.ResolveCommunityIdAsync(user.Id.Value, ct);
        var (accessToken, expiresAt, plainRefresh) =
            jwt.IssueAccessToken(user, communityId, cmd.ClientIp);
        var refreshResult = RefreshToken.Create(
            new RefreshTokenId(Guid.NewGuid()),
            user.Id,
            HashToken(plainRefresh),
            DateTime.UtcNow.AddDays(7),
            cmd.ClientIp ?? "unknown");
        if (refreshResult.IsFailure)
            return refreshResult.Error;

        await refreshRepo.AddAsync(refreshResult.Value, ct);
        await uow.SaveChangesAsync(ct);

        return new AuthTokenResponse(
            accessToken, plainRefresh,
            (int)Math.Ceiling((expiresAt - DateTime.UtcNow).TotalSeconds), expiresAt,
            new UserInfo(user.Id.Value, user.Email, user.FullName, user.Role.ToClaimValue()));
    }

    public static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}