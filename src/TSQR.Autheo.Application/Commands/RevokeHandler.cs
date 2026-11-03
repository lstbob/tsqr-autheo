using System.Security.Cryptography;
using System.Text;
using TSQR.Autheo.Domain;
using TSQR.Common.Errors;
using TSQR.Common.Interactors;
using TSQR.Common.Results;

namespace TSQR.Autheo.Application.Commands;

public sealed class RevokeHandler(
    IRefreshTokenRepository refreshRepo,
    IUnitOfWork uow) : IInteractor<RevokeCommand, Result>
{
    public async Task<Result> ExecuteAsync(RevokeCommand cmd, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(cmd.RefreshToken))
            return new ValidationError("RefreshToken", "Refresh token is required.");

        var tokenHash = HashToken(cmd.RefreshToken);
        var existing = await refreshRepo.GetByTokenHashAsync(tokenHash, ct);
        if (existing is null || existing.RevokedAt is not null)
            return Result.Success();

        existing.Revoke(cmd.ClientIp);
        await refreshRepo.UpdateAsync(existing, ct);
        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }

    public static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}