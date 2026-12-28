using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using TSQR.Autheo.Application.Commands;
using TSQR.Common.Interactors;
using TSQR.Common.Results;

namespace TSQR.Autheo.IntegrationTests;

[Collection(AutheoCollection.Name)]
public sealed class AccountConfirmedIntegrationTests(AutheoFixture fixture)
{
    private const string CountForUser =
        "SELECT COUNT(*) FROM OutboxMessages WHERE EventType = 'AccountConfirmed' AND Payload::text ILIKE '%' || @Id || '%'";

    private Task<long> OutboxRowsAsync(Guid userId) =>
        fixture.ScalarAsync<long>(CountForUser, ("Id", userId.ToString()));

    [Fact]
    public async Task First_password_writes_one_AccountConfirmed_outbox_row()
    {
        var account = await fixture.RegisterAccountAsync();

        Assert.Equal(1, await OutboxRowsAsync(account.Id));
        var payload = await fixture.ScalarAsync<string>(
            "SELECT Payload::text FROM OutboxMessages WHERE EventType = 'AccountConfirmed' AND Payload::text ILIKE '%' || @Id || '%'",
            ("Id", account.Id.ToString()));
        Assert.Contains(account.Email, payload, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Rolled_back_first_password_leaves_no_AccountConfirmed_row()
    {
        using var client = fixture.CreateClient();
        var email = TestAccounts.NewEmail();
        (await TestAccounts.RegisterRawAsync(client, email)).EnsureSuccessStatusCode();
        var link = fixture.Factory.EmailSender.RegistrationLinks.Single(s => s.Email == email);
        var userId = await fixture.ScalarAsync<Guid>("SELECT Id FROM Users WHERE Email = @Email", ("Email", email));

        fixture.Factory.StaleRow.TargetUserId = userId;
        try
        {
            var response = await TestAccounts.SetPasswordRawAsync(client, link.Token, TestAccounts.Password);

            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }
        finally
        {
            fixture.Factory.StaleRow.TargetUserId = null;
        }

        Assert.Equal(0, await OutboxRowsAsync(userId));
        Assert.False(await fixture.ScalarAsync<bool>(
            "SELECT IsEmailConfirmed FROM Users WHERE Id = @Id", ("Id", userId)));
    }

    [Fact]
    public async Task Backfill_twice_leaves_one_row_per_confirmed_user_and_none_for_unconfirmed()
    {
        var database = await fixture.CreateIsolatedDatabaseAsync();
        var confirmedA = Guid.NewGuid();
        var confirmedB = Guid.NewGuid();
        var unconfirmed = Guid.NewGuid();
        await InsertUserAsync(database, confirmedA, "backfill-a@integration.test", confirmed: true);
        await InsertUserAsync(database, confirmedB, "backfill-b@integration.test", confirmed: true);
        await InsertUserAsync(database, unconfirmed, "backfill-c@integration.test", confirmed: false);
        await using var factory = new AutheoWebApplicationFactory(database, fixture.SigningKey);

        for (var run = 1; run <= 2; run++)
        {
            using var scope = factory.Services.CreateScope();
            var handler = scope.ServiceProvider
                .GetRequiredService<IInteractor<PublishAccountConfirmedForExistingUsersCommand, Result<int>>>();
            var result = await handler.ExecuteAsync(new PublishAccountConfirmedForExistingUsersCommand());
            Assert.True(result.IsSuccess);
        }

        Assert.Equal(1, await CountAsync(database, confirmedA));
        Assert.Equal(1, await CountAsync(database, confirmedB));
        Assert.Equal(0, await CountAsync(database, unconfirmed));
        Assert.Equal(2, await ScalarAsync<long>(
            database, "SELECT COUNT(*) FROM OutboxMessages WHERE EventType = 'AccountConfirmed'"));
        Assert.Equal(1, await ScalarAsync<long>(
            database,
            "SELECT COUNT(*) FROM OutboxMessages WHERE EventType = 'AccountConfirmed' AND Payload::text ILIKE '%backfill-a@integration.test%' AND Payload::jsonb->>'fullName' = 'Backfill User'"));
    }

    [Fact]
    public async Task Backfill_after_the_first_password_event_leaves_one_row_for_that_user()
    {
        var account = await fixture.RegisterAccountAsync();
        Assert.Equal(1, await OutboxRowsAsync(account.Id));

        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var handler = scope.ServiceProvider
                .GetRequiredService<IInteractor<PublishAccountConfirmedForExistingUsersCommand, Result<int>>>();
            var result = await handler.ExecuteAsync(new PublishAccountConfirmedForExistingUsersCommand());
            Assert.True(result.IsSuccess);
        }

        Assert.Equal(1, await OutboxRowsAsync(account.Id));
    }

    [Fact]
    public async Task Compare_script_exits_zero_when_emails_match()
    {
        var autheo = await fixture.CreateIsolatedDatabaseAsync();
        var identity = await CreateIdentityDatabaseAsync();
        var one = Guid.NewGuid();
        var two = Guid.NewGuid();
        await InsertUserAsync(autheo, one, "match-one@integration.test", confirmed: true);
        await InsertUserAsync(autheo, two, "match-two@integration.test", confirmed: true);
        await InsertUserAsync(autheo, Guid.NewGuid(), "match-pending@integration.test", confirmed: false);
        await InsertProfileAsync(identity, one, "  Match-One@Integration.TEST ");
        await InsertProfileAsync(identity, two, "match-two@integration.test");

        var result = await RunCompareAsync(autheo, identity);

        Assert.True(result.ExitCode == 0, $"{result.Stdout} {result.Stderr}");
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("different")]
    public async Task Compare_script_reports_user_id_and_fails_when_email_is_missing_or_different(string state)
    {
        var autheo = await fixture.CreateIsolatedDatabaseAsync();
        var identity = await CreateIdentityDatabaseAsync();
        var good = Guid.NewGuid();
        var broken = Guid.NewGuid();
        const string brokenEmail = "secret-broken@integration.test";
        await InsertUserAsync(autheo, good, "fine@integration.test", confirmed: true);
        await InsertUserAsync(autheo, broken, brokenEmail, confirmed: true);
        await InsertProfileAsync(identity, good, "fine@integration.test");
        if (state == "different")
            await InsertProfileAsync(identity, broken, "other-address@integration.test");

        var result = await RunCompareAsync(autheo, identity);

        var output = result.Stdout + result.Stderr;
        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains(broken.ToString(), output, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(good.ToString(), output, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secret-broken", output, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("other-address", output, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("fine@integration", output, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<(long ExitCode, string Stdout, string Stderr)> RunCompareAsync(
        string autheoConnection, string identityConnection)
    {
        var script = Path.Combine(
            InitScriptLocator.FindRepositoryRoot(), "scripts", "compare-confirmed-emails.sh");
        await fixture.CopyToContainerAsync(
            await File.ReadAllBytesAsync(script), "/tmp/compare-confirmed-emails.sh");
        return await fixture.ExecInContainerAsync(
            "env",
            $"AUTHEO_DATABASE_URL={Url(autheoConnection)}",
            $"IDENTITY_DATABASE_URL={Url(identityConnection)}",
            "bash", "/tmp/compare-confirmed-emails.sh");
    }

    private static string Url(string connectionString)
    {
        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        return $"postgresql://postgres:{AutheoFixture.PostgresPassword}@localhost:5432/{builder.Database}";
    }

    private async Task<string> CreateIdentityDatabaseAsync()
    {
        var name = "identity_" + Guid.NewGuid().ToString("N");
        await fixture.ExecuteAsync($"CREATE DATABASE {name}");
        var connection = new NpgsqlConnectionStringBuilder(fixture.ConnectionString) { Database = name }
            .ConnectionString;
        await ExecuteAsync(connection, "CREATE TABLE user_profiles (Id uuid PRIMARY KEY, Email text)");
        return connection;
    }

    private static Task InsertProfileAsync(string connection, Guid id, string email) =>
        ExecuteAsync(connection, "INSERT INTO user_profiles (Id, Email) VALUES (@Id, @Email)",
            ("Id", id), ("Email", email));

    private static Task InsertUserAsync(string connection, Guid id, string email, bool confirmed) =>
        ExecuteAsync(
            connection,
            """
            INSERT INTO Users (Id, Email, PasswordHash, FullName, RoleName, IsActive, IsEmailConfirmed, CreatedAt, UpdatedAt, LastLoginAt)
            VALUES (@Id, @Email, '!', 'Backfill User', 'Regular', TRUE, @Confirmed, now(), now(), NULL)
            """,
            ("Id", id), ("Email", email), ("Confirmed", confirmed));

    private static async Task ExecuteAsync(
        string connectionString, string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<T?> ScalarAsync<T>(string connectionString, string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value);
        var result = await command.ExecuteScalarAsync();
        return result is null or DBNull ? default : (T)result;
    }

    private static Task<long> CountAsync(string database, Guid userId) =>
        ScalarAsync<long>(database, CountForUser, ("Id", userId.ToString()));
}
