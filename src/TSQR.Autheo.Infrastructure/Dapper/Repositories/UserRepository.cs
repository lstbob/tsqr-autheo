using TSQR.Autheo.Domain;

namespace TSQR.Autheo.Infrastructure.Dapper.Repositories;

public sealed class UserRepository(ISqlUnitOfWork uow) : IUserRepository
{
    public async Task<User?> GetByIdAsync(UserId id, CancellationToken cancellationToken = default)
    {
        var row = await uow.Connection.QuerySingleOrDefaultAsync<UserRow>(
            "SELECT Id, Email, PasswordHash, FullName, RoleName, IsActive, IsEmailConfirmed, CreatedAt, UpdatedAt, LastLoginAt, xmin::text::bigint AS RowVersion FROM Users WHERE Id = @Id",
            new { Id = id.Value });
        return row is null ? null : Map(row);
    }

    public async Task<User?> GetByEmailAsync(string email, CancellationToken cancellationToken = default)
    {
        var row = await uow.Connection.QuerySingleOrDefaultAsync<UserRow>(
            "SELECT Id, Email, PasswordHash, FullName, RoleName, IsActive, IsEmailConfirmed, CreatedAt, UpdatedAt, LastLoginAt, xmin::text::bigint AS RowVersion FROM Users WHERE Email = @Email",
            new { Email = email });
        return row is null ? null : Map(row);
    }

    public async Task AddAsync(User user, CancellationToken cancellationToken = default)
    {
        await uow.Connection.ExecuteAsync(
            @"INSERT INTO Users (Id, Email, PasswordHash, FullName, RoleName, IsActive, IsEmailConfirmed, CreatedAt, UpdatedAt, LastLoginAt)
              VALUES (@Id, @Email, @PasswordHash, @FullName, @RoleName, @IsActive, @IsEmailConfirmed, @CreatedAt, @UpdatedAt, @LastLoginAt)",
            new
            {
                Id = user.Id.Value,
                user.Email,
                user.PasswordHash,
                user.FullName,
                RoleName = user.Role.ToString(),
                user.IsActive,
                user.IsEmailConfirmed,
                user.CreatedAt,
                user.UpdatedAt,
                LastLoginAt = (object?)user.LastLoginAt ?? DBNull.Value,
            });
    }

    public async Task UpdateAsync(User user, CancellationToken cancellationToken = default)
    {
        var newRowVersion = await uow.Connection.ExecuteScalarAsync<long?>(
            @"UPDATE Users
                 SET Email = @Email,
                     PasswordHash = @PasswordHash,
                     FullName = @FullName,
                     RoleName = @RoleName,
                     IsActive = @IsActive,
                     IsEmailConfirmed = @IsEmailConfirmed,
                     UpdatedAt = @UpdatedAt,
                     LastLoginAt = @LastLoginAt
               WHERE Id = @Id
                 AND xmin::text::bigint = @RowVersion
             RETURNING xmin::text::bigint",
            new
            {
                Id = user.Id.Value,
                user.Email,
                user.PasswordHash,
                user.FullName,
                RoleName = user.Role.ToString(),
                user.IsActive,
                user.IsEmailConfirmed,
                user.UpdatedAt,
                LastLoginAt = (object?)user.LastLoginAt ?? DBNull.Value,
                user.RowVersion,
            });

        if (newRowVersion is null)
            throw new ConcurrencyConflictException("Users");

        user.SetRowVersion(newRowVersion.Value);
    }

    public async Task RecordLoginAsync(UserId id, DateTime at, CancellationToken cancellationToken = default)
    {
        await uow.Connection.ExecuteAsync(
            "UPDATE Users SET LastLoginAt = GREATEST(COALESCE(LastLoginAt, @At), @At) WHERE Id = @Id",
            new { Id = id.Value, At = at });
        await uow.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> TryRehashPasswordAsync(
        UserId id, string expectedHash, string newHash, DateTime at, CancellationToken cancellationToken = default)
    {
        var affected = await uow.Connection.ExecuteAsync(
            "UPDATE Users SET PasswordHash = @NewHash, UpdatedAt = @At WHERE Id = @Id AND PasswordHash = @ExpectedHash",
            new { Id = id.Value, ExpectedHash = expectedHash, NewHash = newHash, At = at });
        await uow.SaveChangesAsync(cancellationToken);
        return affected == 1;
    }

    private static User Map(UserRow r) => User.Rehydrate(
        new UserId(r.Id),
        r.Email,
        r.PasswordHash,
        r.FullName,
        Enum.Parse<RoleName>(r.RoleName),
        r.IsActive,
        r.IsEmailConfirmed,
        r.CreatedAt,
        r.UpdatedAt,
        r.LastLoginAt,
        r.RowVersion);

    public sealed record UserRow(
        Guid Id,
        string Email,
        string PasswordHash,
        string FullName,
        string RoleName,
        bool IsActive,
        bool IsEmailConfirmed,
        DateTime CreatedAt,
        DateTime UpdatedAt,
        DateTime? LastLoginAt,
        long RowVersion);
}