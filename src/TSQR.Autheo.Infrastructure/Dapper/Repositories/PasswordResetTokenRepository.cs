using TSQR.Autheo.Domain;

namespace TSQR.Autheo.Infrastructure.Dapper.Repositories;

public sealed class PasswordResetTokenRepository(ISqlUnitOfWork uow) : IPasswordResetTokenRepository
{
    public async Task AddAsync(PasswordResetToken token, CancellationToken ct = default)
    {
        await uow.Connection.ExecuteAsync(
            @"INSERT INTO PasswordResetTokens (Id, UserId, TokenHash, ExpiresAt, CreatedAt, IsUsed, UsedAt)
              VALUES (@Id, @UserId, @TokenHash, @ExpiresAt, @CreatedAt, @IsUsed, @UsedAt)",
            new
            {
                token.Id,
                token.UserId,
                token.TokenHash,
                token.ExpiresAt,
                token.CreatedAt,
                token.IsUsed,
                UsedAt = (object?)token.UsedAt ?? DBNull.Value,
            });
    }

    public async Task<PasswordResetToken?> GetByTokenHashAsync(string tokenHash, CancellationToken ct = default)
    {
        var row = await uow.Connection.QuerySingleOrDefaultAsync<PasswordResetTokenRow>(
            @"SELECT Id, UserId, TokenHash, ExpiresAt, CreatedAt, IsUsed, UsedAt
                FROM PasswordResetTokens
               WHERE TokenHash = @TokenHash",
            new { TokenHash = tokenHash });

        return row is null ? null : Map(row);
    }

    public async Task UpdateAsync(PasswordResetToken token, CancellationToken ct = default)
    {
        var affected = await uow.Connection.ExecuteAsync(
            "UPDATE PasswordResetTokens SET IsUsed = @IsUsed, UsedAt = @UsedAt WHERE Id = @Id",
            new { token.Id, token.IsUsed, token.UsedAt });

        if (affected == 0)
            throw new ConcurrencyConflictException("PasswordResetTokens");
    }

    public async Task RevokeAllForUserAsync(Guid userId, CancellationToken ct = default)
    {
        await uow.Connection.ExecuteAsync(
            "UPDATE PasswordResetTokens SET IsUsed = TRUE, UsedAt = @Now WHERE UserId = @UserId AND IsUsed = FALSE",
            new { UserId = userId, Now = DateTime.UtcNow });
    }

    private static PasswordResetToken Map(PasswordResetTokenRow r) =>
        PasswordResetToken.Rehydrate(
            r.Id,
            r.UserId,
            r.TokenHash,
            r.ExpiresAt,
            r.CreatedAt,
            r.IsUsed,
            r.UsedAt);

    public sealed record PasswordResetTokenRow(
        Guid Id,
        Guid UserId,
        string TokenHash,
        DateTime ExpiresAt,
        DateTime CreatedAt,
        bool IsUsed,
        DateTime? UsedAt);
}
