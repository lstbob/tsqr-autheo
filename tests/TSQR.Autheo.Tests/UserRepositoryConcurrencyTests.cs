using TSQR.Autheo.Domain;
using TSQR.Autheo.Infrastructure.Dapper;
using TSQR.Autheo.Infrastructure.Dapper.Repositories;

namespace TSQR.Autheo.Tests;

public class UserRepositoryConcurrencyTests
{
    [Fact]
    public async Task UpdateAsync_WhenRowVersionIsStale_ThrowsConcurrencyConflict()
    {
        var connection = new FakeSqlConnection { ScalarResult = null };
        var repository = new UserRepository(new FakeSqlUnitOfWork(connection));
        var user = NewUser(rowVersion: 42);

        var exception = await Assert.ThrowsAsync<ConcurrencyConflictException>(
            () => repository.UpdateAsync(user));

        Assert.Equal("Users", exception.EntityName);
        Assert.Contains("xmin::text::bigint = @RowVersion", connection.LastSql);
    }

    [Fact]
    public async Task UpdateAsync_WhenRowVersionMatches_RefreshesRowVersion()
    {
        var connection = new FakeSqlConnection { ScalarResult = 99L };
        var repository = new UserRepository(new FakeSqlUnitOfWork(connection));
        var user = NewUser(rowVersion: 42);

        await repository.UpdateAsync(user);

        Assert.Equal(99, user.RowVersion);
    }

    [Fact]
    public async Task A_password_change_based_on_a_stale_row_version_is_refused()
    {
        var connection = new FakeSqlConnection { ScalarResult = null };
        var repository = new UserRepository(new FakeSqlUnitOfWork(connection));
        var user = NewUser(rowVersion: 42);
        Assert.True(user.ChangePassword("second-change-hash").IsSuccess);

        var exception = await Assert.ThrowsAsync<ConcurrencyConflictException>(
            () => repository.UpdateAsync(user));

        Assert.Equal("Users", exception.EntityName);
    }

    [Fact]
    public async Task RecordLoginAsync_DoesNotCheckTheRowVersionAndTouchesOnlyLastLoginAt()
    {
        var connection = new FakeSqlConnection();
        var repository = new UserRepository(new FakeSqlUnitOfWork(connection));

        await repository.RecordLoginAsync(new UserId(Guid.NewGuid()), DateTime.UtcNow);

        Assert.Contains("LastLoginAt", connection.LastSql);
        Assert.DoesNotContain("xmin", connection.LastSql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("RowVersion", connection.LastSql);
        Assert.DoesNotContain("FullName", connection.LastSql);
        Assert.DoesNotContain("PasswordHash", connection.LastSql);
        Assert.DoesNotContain("Email", connection.LastSql);
    }

    [Fact]
    public async Task RecordLoginAsync_WhenTheRowIsGone_DoesNotThrow()
    {
        var connection = new FakeSqlConnection { ExecuteResult = 0 };
        var repository = new UserRepository(new FakeSqlUnitOfWork(connection));

        await repository.RecordLoginAsync(new UserId(Guid.NewGuid()), DateTime.UtcNow);
    }

    [Fact]
    public async Task TryRehashPasswordAsync_WhenAnotherHashIsStored_ReturnsFalse()
    {
        var connection = new FakeSqlConnection { ExecuteResult = 0 };
        var repository = new UserRepository(new FakeSqlUnitOfWork(connection));

        var changed = await repository.TryRehashPasswordAsync(
            new UserId(Guid.NewGuid()), "old-hash", "new-hash", DateTime.UtcNow);

        Assert.False(changed);
        Assert.Contains("PasswordHash", connection.LastSql);
        Assert.DoesNotContain("xmin", connection.LastSql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TryRehashPasswordAsync_WhenTheRowChanged_ReturnsTrue()
    {
        var connection = new FakeSqlConnection { ExecuteResult = 1 };
        var repository = new UserRepository(new FakeSqlUnitOfWork(connection));

        var changed = await repository.TryRehashPasswordAsync(
            new UserId(Guid.NewGuid()), "old-hash", "new-hash", DateTime.UtcNow);

        Assert.True(changed);
    }

    [Fact]
    public async Task RecordLoginAsync_LeavesTheCommitToTheCaller()
    {
        var uow = new FakeSqlUnitOfWork(new FakeSqlConnection());
        var repository = new UserRepository(uow);

        await repository.RecordLoginAsync(new UserId(Guid.NewGuid()), DateTime.UtcNow);

        Assert.Equal(0, uow.SaveCount);
    }

    [Fact]
    public async Task TryRehashPasswordAsync_LeavesTheCommitToTheCaller()
    {
        var uow = new FakeSqlUnitOfWork(new FakeSqlConnection());
        var repository = new UserRepository(uow);

        await repository.TryRehashPasswordAsync(
            new UserId(Guid.NewGuid()), "old-hash", "new-hash", DateTime.UtcNow);

        Assert.Equal(0, uow.SaveCount);
    }

    private static User NewUser(long rowVersion) =>
        User.Rehydrate(
            new UserId(Guid.NewGuid()),
            "user@example.com",
            "password-hash",
            "Test User",
            RoleName.Regular,
            true,
            true,
            DateTime.UtcNow.AddDays(-1),
            DateTime.UtcNow,
            null,
            rowVersion);

    private sealed class FakeSqlConnection : ISqlConnection
    {
        public object? ScalarResult { get; set; }
        public int ExecuteResult { get; set; } = 1;
        public string LastSql { get; private set; } = string.Empty;

        public Task<IEnumerable<T>> QueryAsync<T>(
            string sql,
            object? parameters = null) =>
            Task.FromResult(Enumerable.Empty<T>());

        public Task<T?> QuerySingleOrDefaultAsync<T>(
            string sql,
            object? parameters = null) =>
            Task.FromResult(default(T?));

        public Task<T> ExecuteScalarAsync<T>(
            string sql,
            object? parameters = null)
        {
            LastSql = sql;
            return Task.FromResult((T)ScalarResult!);
        }

        public Task<int> ExecuteAsync(
            string sql,
            object? parameters = null)
        {
            LastSql = sql;
            return Task.FromResult(ExecuteResult);
        }

        public void Dispose() { }
    }

    private sealed class FakeSqlUnitOfWork(ISqlConnection connection) : ISqlUnitOfWork
    {
        public ISqlConnection Connection { get; } = connection;
        public int SaveCount { get; private set; }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            SaveCount++;
            return Task.FromResult(0);
        }
    }
}
