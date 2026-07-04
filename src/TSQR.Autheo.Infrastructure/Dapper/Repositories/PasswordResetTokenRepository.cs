using TSQR.Autheo.Domain;

namespace TSQR.Autheo.Infrastructure.Dapper.Repositories;

public sealed class PasswordResetTokenRepository(ISqlUnitOfWork uow) : IPasswordResetTokenRepository
{
    public async Task AddAsync(PasswordResetToken token, CancellationToken ct = default)
    {
        await uow.Connection.ExecuteAsync(
            @"INSERT INTO PasswordResetTokens (Id, UserId, TokenHash, ExpiresAt, CreatedAt, IsUsed, UsedAt)
              VALUES (@Id, @UserId, @TokenHash, @ExpiresAt, @CreatedAt, @IsUsed, @UsedAt)", token);
    }

    public async Task<PasswordResetToken?> GetByTokenHashAsync(string tokenHash, CancellationToken ct = default)
    {
        return await uow.Connection.QuerySingleOrDefaultAsync<PasswordResetToken>(
            "SELECT * FROM PasswordResetTokens WHERE TokenHash = @TokenHash",
            new { TokenHash = tokenHash });
    }

    public async Task UpdateAsync(PasswordResetToken token, CancellationToken ct = default)
    {
        await uow.Connection.ExecuteAsync(
            "UPDATE PasswordResetTokens SET IsUsed = @IsUsed, UsedAt = @UsedAt WHERE Id = @Id",
            new { token.Id, token.IsUsed, token.UsedAt });
    }

    public async Task RevokeAllForUserAsync(Guid userId, CancellationToken ct = default)
    {
        await uow.Connection.ExecuteAsync(
            "UPDATE PasswordResetTokens SET IsUsed = TRUE, UsedAt = @Now WHERE UserId = @UserId AND IsUsed = FALSE",
            new { UserId = userId, Now = DateTime.UtcNow });
    }
}
