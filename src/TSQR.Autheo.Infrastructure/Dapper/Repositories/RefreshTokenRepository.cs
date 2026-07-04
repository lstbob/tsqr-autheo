using TSQR.Autheo.Domain;

namespace TSQR.Autheo.Infrastructure.Dapper.Repositories;

public sealed class RefreshTokenRepository(ISqlUnitOfWork uow) : IRefreshTokenRepository
{
    public async Task<RefreshToken?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var row = await uow.Connection.QuerySingleOrDefaultAsync<RefreshTokenRow>(
            "SELECT Id, UserId, TokenHash, ExpiresAt, CreatedAt, CreatedByIp, RevokedAt, RevokedByIp, ReplacedByTokenHash FROM RefreshTokens WHERE Id = @Id",
            new { Id = id });
        return row is null ? null : Map(row);
    }

    public async Task<RefreshToken?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default)
    {
        var row = await uow.Connection.QuerySingleOrDefaultAsync<RefreshTokenRow>(
            "SELECT Id, UserId, TokenHash, ExpiresAt, CreatedAt, CreatedByIp, RevokedAt, RevokedByIp, ReplacedByTokenHash FROM RefreshTokens WHERE TokenHash = @TokenHash",
            new { TokenHash = tokenHash });
        return row is null ? null : Map(row);
    }

    public async Task AddAsync(RefreshToken token, CancellationToken cancellationToken = default)
    {
        await uow.Connection.ExecuteAsync(
            @"INSERT INTO RefreshTokens (Id, UserId, TokenHash, ExpiresAt, CreatedAt, CreatedByIp, RevokedAt, RevokedByIp, ReplacedByTokenHash)
              VALUES (@Id, @UserId, @TokenHash, @ExpiresAt, @CreatedAt, @CreatedByIp, @RevokedAt, @RevokedByIp, @ReplacedByTokenHash)",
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
            });
    }

    public void Update(RefreshToken token)
    {
        uow.Connection.ExecuteAsync(
            @"UPDATE RefreshTokens
                 SET RevokedAt = @RevokedAt,
                     RevokedByIp = @RevokedByIp,
                     ReplacedByTokenHash = @ReplacedByTokenHash
               WHERE Id = @Id",
            new
            {
                Id = token.Id.Value,
                RevokedAt = (object?)token.RevokedAt ?? DBNull.Value,
                RevokedByIp = (object?)token.RevokedByIp ?? DBNull.Value,
                ReplacedByTokenHash = (object?)token.ReplacedByTokenHash ?? DBNull.Value,
            }).GetAwaiter().GetResult();
    }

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
            r.ReplacedByTokenHash);

    public sealed record RefreshTokenRow(
        Guid Id,
        Guid UserId,
        string TokenHash,
        DateTime ExpiresAt,
        DateTime CreatedAt,
        string? CreatedByIp,
        DateTime? RevokedAt,
        string? RevokedByIp,
        string? ReplacedByTokenHash);
}