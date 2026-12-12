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
    IJwtTokenService jwt,
    ICommunityResolver communityResolver,
    IRoleGrantSource grantSource,
    ILoginAttemptTracker attempts,
    IUnitOfWork uow) : IInteractor<LoginCommand, Result<AuthTokenResponse>>
{
    private const int MaxEmailLength = 254;

    public LoginHandler(
        IUserRepository userRepo,
        IRefreshTokenRepository refreshRepo,
        IPasswordHasher hasher,
        IJwtTokenService jwt,
        ICommunityResolver communityResolver,
        ILoginAttemptTracker attempts,
        IUnitOfWork uow)
        : this(userRepo, refreshRepo, hasher, jwt, communityResolver, new StaticRoleGrantSource(), attempts, uow)
    {
    }

    public async Task<Result<AuthTokenResponse>> ExecuteAsync(LoginCommand cmd, CancellationToken ct = default)
    {
        var email = (cmd.Email ?? "").Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(cmd.Password))
            return new ValidationError("Credentials", "Email and password are required.");

        if (email.Length > MaxEmailLength)
            return new ValidationError("Credentials", "Invalid email or password.");

        if (!attempts.TryBeginAttempt(email))
            return new ValidationError("Credentials", "Too many failed sign-in attempts. Try again later.");

        var user = await userRepo.GetByEmailAsync(email, ct);
        var verified = hasher.Verify(cmd.Password, user?.PasswordHash ?? hasher.DummyHash);
        if (user is null || !user.IsActive || !verified)
            return new ValidationError("Credentials", "Invalid email or password.");

        attempts.Reset(email);
        var communityId = await communityResolver.ResolveCommunityIdAsync(user.Id.Value, ct);
        var grants = await grantSource.ResolveAsync(user, communityId, ct);
        if (grants.IsFailure)
            return grants.Error;

        if (hasher.NeedsRehash(user.PasswordHash))
        {
            var rehash = user.ChangePassword(hasher.Hash(cmd.Password));
            if (rehash.IsFailure)
                return rehash.Error;
        }

        user.RecordLogin(DateTime.UtcNow);
        await userRepo.UpdateAsync(user, ct);

        var (accessToken, expiresAt, plainRefresh) =
            jwt.IssueAccessToken(user, communityId, grants.Value, cmd.ClientIp);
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
            new UserInfo(user.Id.Value, user.Email, user.FullName, grants.Value.Role));
    }

    public static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}