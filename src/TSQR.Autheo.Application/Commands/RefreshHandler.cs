using System.Security.Cryptography;
using System.Text;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Domain;
using TSQR.Common.Errors;
using TSQR.Common.Interactors;
using TSQR.Common.Results;

namespace TSQR.Autheo.Application.Commands;

public sealed class RefreshHandler(
    IUserRepository userRepo,
    IRefreshTokenRepository refreshRepo,
    IJwtTokenService jwt,
    ICommunityResolver communityResolver,
    IRoleGrantSource grantSource,
    IUnitOfWork uow) : IInteractor<RefreshCommand, Result<AuthTokenResponse>>
{
    public async Task<Result<AuthTokenResponse>> ExecuteAsync(RefreshCommand cmd, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(cmd.RefreshToken))
            return new ValidationError("RefreshToken", "Refresh token is required.");

        var tokenHash = HashToken(cmd.RefreshToken);
        var existing = await refreshRepo.GetByTokenHashAsync(tokenHash, ct);

        if (existing is null)
            return new ValidationError("RefreshToken", "Refresh token not recognized.");

        // Reuse detection: an already-revoked token offered again means refresh
        // theft — revoke the entire family chain. Revoke() preserves the
        // original RevokedAt/RevokedByIp audit trail.
        if (existing.RevokedAt is not null)
            return await RejectReuseAsync(existing, cmd.ClientIp, refreshRepo, uow, ct);

        if (!existing.IsActive)
        {
            existing.Revoke(cmd.ClientIp);
            await refreshRepo.UpdateAsync(existing, ct);
            await uow.SaveChangesAsync(ct);
            return new ValidationError("RefreshToken", "Refresh token is no longer active.");
        }

        var user = await userRepo.GetByIdAsync(existing.UserId, ct);
        if (user is null || !user.IsActive)
            return new ValidationError("Credentials", "User is not active.");

        var communityId = await communityResolver.ResolveCommunityIdAsync(user.Id.Value, ct);
        var grants = await grantSource.ResolveAsync(user, communityId, ct);
        if (grants.IsFailure)
            return grants.Error;

        var (accessToken, expiresAt, plainRefresh) =
            jwt.IssueAccessToken(user, communityId, grants.Value, cmd.ClientIp);
        var rotateResult = existing.Rotate(HashToken(plainRefresh), DateTime.UtcNow.AddDays(7), cmd.ClientIp);
        if (rotateResult.IsFailure)
            return rotateResult.Error;
        var replacement = rotateResult.Value;

        // The conditional parent update is the optimistic lock. If another
        // request rotated this token between our read and write, we must not
        // insert a second replacement and fork the family chain.
        if (!await refreshRepo.TryUpdateRotationAsync(existing, ct))
        {
            var current = await refreshRepo.GetByTokenHashAsync(tokenHash, ct);
            if (current is not null)
                return await RejectReuseAsync(current, cmd.ClientIp, refreshRepo, uow, ct);

            await uow.SaveChangesAsync(ct);
            return new ValidationError("RefreshToken", "Refresh token has been revoked.");
        }

        await refreshRepo.AddAsync(replacement, ct);
        await uow.SaveChangesAsync(ct);

        return new AuthTokenResponse(
            accessToken, plainRefresh,
            (int)Math.Ceiling((expiresAt - DateTime.UtcNow).TotalSeconds), expiresAt,
            new UserInfo(user.Id.Value, user.Email, user.FullName, grants.Value.Role));
    }

    private static async Task<Result<AuthTokenResponse>> RejectReuseAsync(
        RefreshToken token,
        string? clientIp,
        IRefreshTokenRepository refreshRepo,
        IUnitOfWork uow,
        CancellationToken ct)
    {
        token.Revoke(clientIp, reuseDetected: true);
        await refreshRepo.UpdateAsync(token, ct);
        await RevokeDescendantsAsync(token, refreshRepo, ct);
        await uow.SaveChangesAsync(ct);
        return new ValidationError("RefreshToken", "Refresh token has been revoked.");
    }

    private static async Task RevokeDescendantsAsync(
        RefreshToken start,
        IRefreshTokenRepository refreshRepo,
        CancellationToken ct)
    {
        var cursor = start;
        while (!string.IsNullOrEmpty(cursor.ReplacedByTokenHash))
        {
            var next = await refreshRepo.GetByTokenHashAsync(cursor.ReplacedByTokenHash!, ct);
            if (next is null) break;
            if (next.RevokedAt is null)
            {
                next.Revoke("system", reuseDetected: true);
                await refreshRepo.UpdateAsync(next, ct);
            }
            cursor = next;
        }
    }

    public static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
