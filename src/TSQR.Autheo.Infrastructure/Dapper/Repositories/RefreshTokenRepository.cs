using TSQR.Autheo.Domain;

namespace TSQR.Autheo.Infrastructure.Dapper.Repositories;

public sealed class RefreshTokenRepository(ISqlUnitOfWork uow) : IRefreshTokenRepository
{
    public async Task<RefreshToken?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var row = await uow.Connection.QuerySingleOrDefaultAsync<RefreshTokenRow>(
            "SELECT Id, UserId, TokenHash, ExpiresAt, CreatedAt, CreatedByIp, RevokedAt, RevokedByIp, ReplacedByTokenHash, RevokedReasonIsReuse FROM RefreshTokens WHERE Id = @Id",
            new { Id = id });
        return row is null ? null : Map(row);
    }

    public async Task<RefreshToken?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default)
    {
        var row = await uow.Connection.QuerySingleOrDefaultAsync<RefreshTokenRow>(
            "SELECT Id, UserId, TokenHash, ExpiresAt, CreatedAt, CreatedByIp, RevokedAt, RevokedByIp, ReplacedByTokenHash, RevokedReasonIsReuse FROM RefreshTokens WHERE TokenHash = @TokenHash",
            new { TokenHash = tokenHash });
        return row is null ? null : Map(row);
    }

    public async Task AddAsync(RefreshToken token, CancellationToken cancellationToken = default)
    {
        await uow.Connection.ExecuteAsync(
            @"INSERT INTO RefreshTokens (Id, UserId, TokenHash, ExpiresAt, CreatedAt, CreatedByIp, RevokedAt, RevokedByIp, ReplacedByTokenHash, RevokedReasonIsReuse)
              VALUES (@Id, @UserId, @TokenHash, @ExpiresAt, @CreatedAt, @CreatedByIp, @RevokedAt, @RevokedByIp, @ReplacedByTokenHash, @RevokedReasonIsReuse)",
            new
            {
                Id = token.Id.Value,
                UserId = token.UserId.Value,
                token.TokenHash,
                token.ExpiresAt,
                token.CreatedAt,
                token.CreatedByIp,
                RevokedAt = (object?)token.RevokedAt ?? DBNull.Value,
                RevokedByIp = (object?)token.RevokedByIp ?? DBNull.Value,
                ReplacedByTokenHash = (object?)token.ReplacedByTokenHash ?? DBNull.Value,
                RevokedReasonIsReuse = (object?)token.RevokedReasonIsReuse ?? DBNull.Value,
            });
    }

    public async Task<bool> TryUpdateRotationAsync(
        RefreshToken token,
        CancellationToken cancellationToken = default)
    {
        // The predicate is the optimistic lock. A second concurrent refresh of
        // the same parent blocks on the row lock, then re-evaluates this WHERE
        // clause after the winner commits and sees zero rows.
        var affected = await uow.Connection.ExecuteAsync(
            @"UPDATE RefreshTokens
                 SET RevokedAt = @RevokedAt,
                     RevokedByIp = @RevokedByIp,
                     ReplacedByTokenHash = @ReplacedByTokenHash,
                     RevokedReasonIsReuse = @RevokedReasonIsReuse
               WHERE Id = @Id
                 AND RevokedAt IS NULL
                 AND ReplacedByTokenHash IS NULL
                 AND RevokedReasonIsReuse IS NULL",
            ToParameters(token));

        return affected == 1;
    }

    public async Task UpdateAsync(
        RefreshToken token,
        CancellationToken cancellationToken = default)
    {
        var affected = await uow.Connection.ExecuteAsync(
            @"UPDATE RefreshTokens
                 SET RevokedAt = @RevokedAt,
                     RevokedByIp = @RevokedByIp,
                     ReplacedByTokenHash = @ReplacedByTokenHash,
                     RevokedReasonIsReuse = @RevokedReasonIsReuse
               WHERE Id = @Id",
            ToParameters(token));

        if (affected == 0)
            throw new ConcurrencyConflictException("RefreshTokens");
    }

    public async Task<int> RevokeAllForUserAsync(
        UserId userId,
        string? revokedByIp,
        CancellationToken cancellationToken = default) =>
        await uow.Connection.ExecuteAsync(
            @"UPDATE RefreshTokens
                 SET RevokedAt = @RevokedAt,
                     RevokedByIp = @RevokedByIp
               WHERE UserId = @UserId
                 AND RevokedAt IS NULL",
            new
            {
                UserId = userId.Value,
                RevokedAt = DateTime.UtcNow,
                RevokedByIp = revokedByIp ?? "unknown",
            });

    private static object ToParameters(RefreshToken token) =>
        new
        {
            Id = token.Id.Value,
            RevokedAt = (object?)token.RevokedAt ?? DBNull.Value,
            RevokedByIp = (object?)token.RevokedByIp ?? DBNull.Value,
            ReplacedByTokenHash = (object?)token.ReplacedByTokenHash ?? DBNull.Value,
            RevokedReasonIsReuse = (object?)token.RevokedReasonIsReuse ?? DBNull.Value,
        };

    private static RefreshToken Map(RefreshTokenRow r) =>
        RefreshToken.Rehydrate(
            new RefreshTokenId(r.Id),
            new UserId(r.UserId),
            r.TokenHash,
            r.ExpiresAt,
            r.CreatedAt,
            r.CreatedByIp,
            r.RevokedAt,
            r.RevokedByIp,
            r.ReplacedByTokenHash,
            r.RevokedReasonIsReuse);

    public sealed record RefreshTokenRow(
        Guid Id,
        Guid UserId,
        string TokenHash,
        DateTime ExpiresAt,
        DateTime CreatedAt,
        string? CreatedByIp,
        DateTime? RevokedAt,
        string? RevokedByIp,
        string? ReplacedByTokenHash,
        bool? RevokedReasonIsReuse);
}