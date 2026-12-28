using System.Reflection;
using Npgsql;
using TSQR.Autheo.Infrastructure.Dapper;
using TSQR.Common.Messaging;

namespace TSQR.Autheo.IntegrationTests;

[Collection(AutheoCollection.Name)]
public sealed class UnitOfWorkCommitFailureIntegrationTests(AutheoFixture fixture)
{
    private static async Task<Guid> InsertUserAsync(DapperUnitOfWork uow)
    {
        var id = Guid.NewGuid();
        await uow.Connection.ExecuteAsync(
            """
            INSERT INTO Users (Id, Email, PasswordHash, FullName, RoleName, IsActive, IsEmailConfirmed, CreatedAt, UpdatedAt, LastLoginAt)
            VALUES (@Id, @Email, 'hash', 'Commit Failure', 'Regular', TRUE, TRUE, now(), now(), NULL)
            """,
            new { Id = id, Email = $"commit-failure-{id:N}@example.test" });
        return id;
    }

    private async Task EndSessionAsync(DapperUnitOfWork uow)
    {
        var pid = await uow.Connection.ExecuteScalarAsync<int>("SELECT pg_backend_pid()");
        await fixture.ScalarAsync<bool>("SELECT pg_terminate_backend(@Pid)", ("Pid", pid));
    }

    private static bool HoldsTransaction(DapperUnitOfWork uow) =>
        typeof(DapperUnitOfWork)
            .GetField("_transaction", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(uow) is not null;

    private Task<long> CountUsersAsync(Guid id) =>
        fixture.ScalarAsync<long>("SELECT count(*) FROM Users WHERE Id = @Id", ("Id", id));

    [Fact]
    public async Task A_commit_that_fails_with_a_temporary_error_throws_and_stores_no_row()
    {
        using var uow = new DapperUnitOfWork(fixture.ConnectionString);
        var id = await InsertUserAsync(uow);
        await EndSessionAsync(uow);

        await Assert.ThrowsAnyAsync<NpgsqlException>(() => uow.SaveChangesAsync());

        Assert.Equal(0, await CountUsersAsync(id));
    }

    [Fact]
    public async Task A_failed_commit_leaves_the_unit_of_work_without_a_transaction()
    {
        var uow = new DapperUnitOfWork(fixture.ConnectionString);
        await InsertUserAsync(uow);
        await EndSessionAsync(uow);

        await Assert.ThrowsAnyAsync<NpgsqlException>(() => uow.SaveChangesAsync());

        Assert.False(HoldsTransaction(uow));
        var exception = Record.Exception(uow.Dispose);
        Assert.Null(exception);
    }

    [Fact]
    public async Task A_successful_commit_leaves_the_unit_of_work_without_a_transaction()
    {
        using var uow = new DapperUnitOfWork(fixture.ConnectionString);
        var id = await InsertUserAsync(uow);

        await uow.SaveChangesAsync();

        Assert.False(HoldsTransaction(uow));
        Assert.Equal(1, await CountUsersAsync(id));
        await fixture.ExecuteAsync("DELETE FROM Users WHERE Id = @Id", ("Id", id));
    }

    [Fact]
    public async Task The_inbox_commit_throws_when_the_commit_fails()
    {
        using var uow = new DapperUnitOfWork(fixture.ConnectionString);
        IInboxUnitOfWork inbox = new SqlInboxUnitOfWork(uow);
        await inbox.BeginAsync(CancellationToken.None);
        var id = await InsertUserAsync(uow);
        await EndSessionAsync(uow);

        await Assert.ThrowsAnyAsync<NpgsqlException>(() => inbox.CommitAsync(CancellationToken.None));

        Assert.Equal(0, await CountUsersAsync(id));
    }

    [Fact]
    public async Task A_serialization_failure_at_commit_throws_once_and_stores_no_row()
    {
        var name = $"commit_probe_{Guid.NewGuid():N}";
        await fixture.ExecuteAsync(
            $$"""
            CREATE TABLE {{name}} (Id UUID PRIMARY KEY);
            CREATE FUNCTION {{name}}_fail() RETURNS trigger AS $$
            BEGIN
                RAISE EXCEPTION 'serialization failure at commit' USING ERRCODE = '40001';
            END;
            $$ LANGUAGE plpgsql;
            CREATE CONSTRAINT TRIGGER {{name}}_trg AFTER INSERT ON {{name}}
                DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION {{name}}_fail();
            """);
        try
        {
            using var uow = new DapperUnitOfWork(fixture.ConnectionString);
            var id = Guid.NewGuid();
            await uow.Connection.ExecuteAsync($"INSERT INTO {name} (Id) VALUES (@Id)", new { Id = id });

            var exception = await Assert.ThrowsAsync<PostgresException>(() => uow.SaveChangesAsync());

            Assert.Equal("40001", exception.SqlState);
            Assert.True(exception.IsTransient);
            Assert.Equal(0, await fixture.ScalarAsync<long>($"SELECT count(*) FROM {name}"));
            Assert.False(HoldsTransaction(uow));
        }
        finally
        {
            await fixture.ExecuteAsync($"DROP TABLE {name}; DROP FUNCTION {name}_fail();");
        }
    }
}
