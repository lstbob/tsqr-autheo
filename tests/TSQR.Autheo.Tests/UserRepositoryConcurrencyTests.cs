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

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(0);
    }
}
