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
        // theft — revoke the entire family chain.
        if (existing.RevokedAt is not null)
        {
            existing.Revoke(cmd.ClientIp, reuseDetected: true);
            refreshRepo.Update(existing);
            await RevokeDescendantsAsync(existing, refreshRepo, ct);
            await uow.SaveChangesAsync(ct);
            return new ValidationError("RefreshToken", "Refresh token has been revoked.");
        }

        if (!existing.IsActive)
        {
            existing.Revoke(cmd.ClientIp);
            refreshRepo.Update(existing);
            await uow.SaveChangesAsync(ct);
            return new ValidationError("RefreshToken", "Refresh token is no longer active.");
        }

        var user = await userRepo.GetByIdAsync(existing.UserId, ct);
        if (user is null || !user.IsActive)
            return new ValidationError("Credentials", "User is not active.");

        var (accessToken, expiresAt, plainRefresh) = jwt.IssueAccessToken(user, cmd.ClientIp);
        var replacement = existing.Rotate(HashToken(plainRefresh), DateTime.UtcNow.AddDays(7), cmd.ClientIp);
        await refreshRepo.AddAsync(replacement, ct);
        refreshRepo.Update(existing);
        await uow.SaveChangesAsync(ct);

        return new AuthTokenResponse(
            accessToken, plainRefresh,
            (int)Math.Ceiling((expiresAt - DateTime.UtcNow).TotalSeconds), expiresAt,
            new UserInfo(user.Id.Value, user.Email, user.FullName, user.Role.ToClaimValue(), user.MemberId));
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
                refreshRepo.Update(next);
            }
            cursor = next;
        }
    }

    public static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}