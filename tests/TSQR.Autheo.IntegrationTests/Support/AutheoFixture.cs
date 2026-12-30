using Npgsql;
using TSQR.Autheo.Application.Services;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;

namespace TSQR.Autheo.IntegrationTests;

public sealed class AutheoFixture : IAsyncLifetime
{
    private const string DatabaseName = "tsqr_autheo";
    public const string PostgresPassword = "dummy-postgres-password";

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:16")
        .WithDatabase(DatabaseName)
        .WithPassword(PostgresPassword)
        .Build();

    private const string BrokerUser = "dummy-broker-user";
    public const string BrokerPassword = "dummy-broker-password";

    private readonly RabbitMqContainer _broker = new RabbitMqBuilder("rabbitmq:4")
        .WithUsername(BrokerUser)
        .WithPassword(BrokerPassword)
        .Build();

    private readonly List<string> _appliedScripts = [];

    public TestSigningKey SigningKey { get; } = new();
    public TestTokenFactory Tokens => new(SigningKey);
    public AutheoWebApplicationFactory Factory { get; private set; } = null!;
    public AutheoWebApplicationFactory ProjectionFactory { get; private set; } = null!;
    public BrokerSettings Broker => new(
        _broker.Hostname, _broker.GetMappedPublicPort(5672), BrokerUser, BrokerPassword);
    public string ConnectionString => _container.GetConnectionString();
    public IReadOnlyList<string> AppliedScripts => _appliedScripts;

    public async Task InitializeAsync()
    {
        await Task.WhenAll(_container.StartAsync(), _broker.StartAsync());
        await ApplyInitScriptsAsync();
        await SeedAdminAsync();
        Factory = new AutheoWebApplicationFactory(ConnectionString, SigningKey);
        ProjectionFactory = new AutheoWebApplicationFactory(
            ConnectionString, SigningKey, useProjectionResolver: true, broker: Broker);
        _ = ProjectionFactory.Services;
        await Broker.WaitForConsumerQueueAsync(TimeSpan.FromSeconds(60));
    }

    public async Task DisposeAsync()
    {
        if (Factory is not null)
            await Factory.DisposeAsync();
        if (ProjectionFactory is not null)
            await ProjectionFactory.DisposeAsync();
        await _container.DisposeAsync();
        await _broker.DisposeAsync();
    }

    public async Task ApplyInitScriptsAsync()
    {
        _appliedScripts.Clear();
        _appliedScripts.AddRange(await ApplyScriptsAsync(null));
    }

    public async Task<string> CreateIsolatedDatabaseAsync()
    {
        var name = "autheo_" + Guid.NewGuid().ToString("N");
        await using (var connection = await OpenConnectionAsync())
        await using (var command = new NpgsqlCommand($"CREATE DATABASE {name}", connection))
            await command.ExecuteNonQueryAsync();
        await ApplyScriptsAsync(name);
        return new NpgsqlConnectionStringBuilder(ConnectionString) { Database = name }.ConnectionString;
    }

    private async Task<List<string>> ApplyScriptsAsync(string? database)
    {
        var applied = new List<string>();
        var prefix = (database is null ? "" : $"\\connect {database}\n") + "\\set ON_ERROR_STOP on\n";
        var journal = await _container.ExecScriptAsync(
            prefix + "CREATE TABLE IF NOT EXISTS public.\"_SchemaVersions\" (script_name text PRIMARY KEY);");
        if (journal.ExitCode != 0)
            throw new InvalidOperationException($"The _SchemaVersions table was not created: {journal.Stderr}");

        foreach (var path in InfraScripts.FindAll())
        {
            var body = await File.ReadAllTextAsync(path);
            if (database is not null)
                body = body.Replace("\\connect " + DatabaseName, "\\connect " + database, StringComparison.Ordinal);
            var script = prefix + body;
            var result = await _container.ExecScriptAsync(script);
            if (result.ExitCode != 0)
                throw new InvalidOperationException(
                    $"Init script {Path.GetFileName(path)} failed with exit code {result.ExitCode}: {result.Stderr}");
            applied.Add(Path.GetFileName(path));
        }

        return applied;
    }

    private Task<int> SeedAdminAsync() =>
        ExecuteAsync(
            """
            INSERT INTO Users (Id, Email, PasswordHash, FullName, RoleName, IsActive, IsEmailConfirmed, CreatedAt, UpdatedAt, LastLoginAt)
            VALUES (@Id, @Email, @Hash, 'Integration Administrator', 'Admin', TRUE, TRUE, now(), now(), NULL)
            ON CONFLICT (Email) DO NOTHING
            """,
            ("Id", Guid.NewGuid()),
            ("Email", TestAccounts.AdminEmail),
            ("Hash", new Pbkdf2PasswordHasher().Hash(TestAccounts.Password)));

    public HttpClient CreateClient()
    {
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Forwarded-For", UniqueAddress());
        return client;
    }

    public async Task<TestAccount> RegisterAccountAsync()
    {
        var (id, email, link) = await CreateUnconfirmedAccountAsync();
        using var client = CreateClient();
        (await TestAccounts.SetPasswordRawAsync(client, link, TestAccounts.Password)).EnsureSuccessStatusCode();
        return new TestAccount(id, email, TestAccounts.Password);
    }

    public async Task<(Guid Id, string Email, string Token)> CreateUnconfirmedAccountAsync()
    {
        var id = Guid.NewGuid();
        var email = TestAccounts.NewEmail();
        await MembershipEvents.HandleAsync(ProjectionFactory, MembershipEvents.Registered(id, email, "Integration User"));
        var link = ProjectionFactory.EmailSender.RegistrationLinks.Single(s => s.Email == email);
        return (id, email, link.Token);
    }

    public HttpClient CreateProjectionClient()
    {
        var client = ProjectionFactory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Forwarded-For", UniqueAddress());
        return client;
    }

    public Task CopyToContainerAsync(byte[] content, string path) =>
        _container.CopyAsync(content, path);

    public async Task<(long ExitCode, string Stdout, string Stderr)> ExecInContainerAsync(
        params string[] command)
    {
        var result = await _container.ExecAsync(command);
        return (result.ExitCode ?? -1, result.Stdout, result.Stderr);
    }

    public async Task<NpgsqlConnection> OpenConnectionAsync()
    {
        var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        return connection;
    }

    public async Task<T?> ScalarAsync<T>(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await OpenConnectionAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value);
        var result = await command.ExecuteScalarAsync();
        return result is null or DBNull ? default : (T)result;
    }

    public async Task<int> ExecuteAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await OpenConnectionAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value);
        return await command.ExecuteNonQueryAsync();
    }

    private static string UniqueAddress()
    {
        var bytes = Guid.NewGuid().ToByteArray();
        return $"10.{bytes[0]}.{bytes[1]}.{bytes[2]}";
    }
}
