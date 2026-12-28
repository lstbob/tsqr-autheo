using System.Xml.Linq;
using Npgsql;

namespace TSQR.Autheo.IntegrationTests;

[Collection(AutheoCollection.Name)]
public sealed class DatabaseSchemaIntegrationTests(AutheoFixture fixture)
{
    [Fact]
    public async Task The_WebApi_runs_in_memory_against_a_PostgreSQL_container()
    {
        using var client = fixture.CreateClient();

        var response = await client.GetAsync("/api/auth/health");

        response.EnsureSuccessStatusCode();
        var version = await fixture.ScalarAsync<string>("SHOW server_version");
        Assert.StartsWith("16.", version);
        var account = await fixture.RegisterAccountAsync();
        var stored = await fixture.ScalarAsync<long>(
            "SELECT COUNT(*) FROM Users WHERE Id = @Id", ("Id", account.Id));
        Assert.Equal(1, stored);
    }

    [Fact]
    public async Task The_init_scripts_are_applied_in_file_name_order()
    {
        var applied = fixture.AppliedScripts
            .Where(name => name.Contains("autheo", StringComparison.Ordinal))
            .ToList();

        Assert.NotEmpty(applied);
        Assert.Equal(applied.OrderBy(name => name, StringComparer.Ordinal), applied);
        Assert.Contains("03-autheo.sql", applied);
        Assert.Contains("19-autheo-drop-memberid.sql", applied);
        Assert.Contains("22-autheo-schema-hardening.sql", applied);

        foreach (var table in new[] { "users", "refreshtokens", "passwordresettokens" })
        {
            var exists = await fixture.ScalarAsync<bool>(
                "SELECT to_regclass(@Table) IS NOT NULL", ("Table", table));
            Assert.True(exists, $"The table {table} does not exist.");
        }
    }

    [Fact]
    public async Task The_migration_scripts_are_applied_after_the_infra_scripts_in_file_name_order()
    {
        var applied = fixture.AppliedScripts;
        var infra = applied.Where(name => name.Contains("autheo", StringComparison.Ordinal)).ToList();
        var migrations = applied.Except(infra).ToList();

        Assert.NotEmpty(infra);
        Assert.Contains("0001_comment_schema_versions.sql", migrations);
        Assert.Contains("0002_outbox_messages.sql", migrations);
        Assert.Equal(infra.Concat(migrations), applied);
        Assert.Equal(migrations.OrderBy(name => name, StringComparer.Ordinal), migrations);
        Assert.Equal(
            InfraScripts.FindMigrationScripts().Select(Path.GetFileName),
            migrations);
        Assert.True(await fixture.ScalarAsync<bool>(
            "SELECT to_regclass(@Table) IS NOT NULL", ("Table", "outboxmessages")),
            "The table OutboxMessages does not exist.");
    }

    [Fact]
    public void The_containers_use_dummy_passwords()
    {
        var postgresPassword = new NpgsqlConnectionStringBuilder(fixture.ConnectionString).Password;

        Assert.Contains("dummy", postgresPassword);
        Assert.Contains("dummy", fixture.Broker.Password);
        Assert.Contains("dummy", AutheoFixture.PostgresPassword);
        Assert.Contains("dummy", AutheoFixture.BrokerPassword);
    }

    [Fact]
    public async Task The_login_attempts_script_is_applied()
    {
        Assert.Contains("35-autheo-login-attempts.sql", fixture.AppliedScripts);
        var exists = await fixture.ScalarAsync<bool>(
            "SELECT to_regclass(@Table) IS NOT NULL", ("Table", "login_attempts"));
        Assert.True(exists, "The table login_attempts does not exist.");
    }

    [Fact]
    public async Task The_init_scripts_are_safe_to_run_twice()
    {
        var firstRun = fixture.AppliedScripts.ToArray();

        var exception = await Record.ExceptionAsync(fixture.ApplyInitScriptsAsync);

        Assert.Null(exception);
        Assert.Equal(firstRun, fixture.AppliedScripts);
    }

    [Fact]
    public async Task Community_membership_tables_exist()
    {
        Assert.Contains("41-autheo-community-membership.sql", fixture.AppliedScripts);

        foreach (var table in new[] { "community_memberships", "processed_integration_events" })
        {
            var exists = await fixture.ScalarAsync<bool>(
                "SELECT to_regclass(@Table) IS NOT NULL", ("Table", table));
            Assert.True(exists, $"The table {table} does not exist.");
        }

        var exception = await Record.ExceptionAsync(fixture.ApplyInitScriptsAsync);
        Assert.Null(exception);
    }

    [Fact]
    public async Task The_role_check_constraint_rejects_an_unknown_role()
    {
        var exception = await Assert.ThrowsAsync<PostgresException>(() => fixture.ExecuteAsync(
            @"INSERT INTO Users (Id, Email, PasswordHash, FullName, RoleName)
              VALUES (@Id, @Email, 'x', 'Bad Role', 'Superuser')",
            ("Id", Guid.NewGuid()), ("Email", TestAccounts.NewEmail())));

        Assert.Equal("ck_users_rolename", exception.ConstraintName?.ToLowerInvariant());
    }

    [Fact]
    public void Missing_init_scripts_stop_the_suite_with_a_clear_message()
    {
        var missing = Path.Combine(Path.GetTempPath(), "tsqr-missing-" + Guid.NewGuid().ToString("N"));

        var exception = Assert.ThrowsAny<Exception>(() => InitScriptLocator.FindScripts(missing));

        Assert.IsType<DirectoryNotFoundException>(exception);
        Assert.Contains(missing, exception.Message);
    }

    [Fact]
    public void An_existing_directory_without_autheo_scripts_stops_the_suite_with_a_clear_message()
    {
        var empty = Directory.CreateTempSubdirectory("tsqr-empty-").FullName;
        try
        {
            var exception = Assert.ThrowsAny<Exception>(() => InitScriptLocator.FindScripts(empty));

            Assert.Contains(empty, exception.Message);
        }
        finally
        {
            Directory.Delete(empty);
        }
    }

    [Fact]
    public void The_Integration_filter_selects_every_integration_test()
    {
        var integrationTypes = typeof(AutheoFixture).Assembly.GetTypes()
            .Where(t => t.GetMethods().Any(m => m.GetCustomAttributes(typeof(FactAttribute), true).Length > 0))
            .ToList();

        Assert.NotEmpty(integrationTypes);
        Assert.All(integrationTypes, t => Assert.Contains("Integration", t.FullName));
    }

    [Fact]
    public void The_unit_filter_selects_none_of_the_integration_tests()
    {
        var unitProject = Path.Combine(InitScriptLocator.FindRepositoryRoot(), "tests", "TSQR.Autheo.Tests");

        var unitSources = Directory.GetFiles(unitProject, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .ToList();

        Assert.NotEmpty(unitSources);
        Assert.All(unitSources, path => Assert.DoesNotContain(
            "Integration",
            File.ReadAllText(path).Replace("IntegrationEvent", string.Empty, StringComparison.Ordinal)));
    }

    [Fact]
    public void The_project_TSQR_Autheo_IntegrationTests_is_in_the_solution()
    {
        var solution = Path.Combine(InitScriptLocator.FindRepositoryRoot(), "TSQR.Autheo.slnx");

        var projects = XDocument.Load(solution)
            .Descendants("Project")
            .Select(p => (string?)p.Attribute("Path"))
            .ToList();

        Assert.Contains(
            "tests/TSQR.Autheo.IntegrationTests/TSQR.Autheo.IntegrationTests.csproj", projects);
    }
}
