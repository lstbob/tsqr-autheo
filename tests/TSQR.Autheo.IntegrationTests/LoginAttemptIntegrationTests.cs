using System.Net;
using System.Net.Http.Json;
using TSQR.Autheo.WebApi.Controllers.Dtos;

namespace TSQR.Autheo.IntegrationTests;

[Collection(AutheoCollection.Name)]
public sealed class LoginAttemptIntegrationTests(AutheoFixture fixture)
{
    private const string Locked = "Too many failed sign-in attempts. Try again later.";
    private const string Invalid = "Invalid email or password.";
    private const string WrongPassword = "Wrong-Test-Pass-99";

    private static HttpClient NewClient(AutheoWebApplicationFactory factory)
    {
        var client = factory.CreateClient();
        var bytes = Guid.NewGuid().ToByteArray();
        client.DefaultRequestHeaders.Add("X-Forwarded-For", $"10.{bytes[0]}.{bytes[1]}.{bytes[2]}");
        return client;
    }

    private static async Task<string?> MessageAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ErrorResponse>())?.Message;

    private static async Task FailAsync(AutheoWebApplicationFactory factory, string email, int times)
    {
        for (var i = 0; i < times; i++)
        {
            using var client = NewClient(factory);
            var response = await TestAccounts.LoginRawAsync(client, email, WrongPassword);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
    }

    [Fact]
    public async Task A_failed_sign_in_is_stored_in_the_database()
    {
        using var client = fixture.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);

        await TestAccounts.LoginRawAsync(client, account.Email, WrongPassword);

        var failures = await fixture.ScalarAsync<int>(
            "SELECT failures FROM login_attempts WHERE email_key = @Key", ("Key", account.Email.ToLowerInvariant()));
        Assert.Equal(1, failures);
    }

    [Fact]
    public async Task Lockout_survives_an_autheo_restart()
    {
        using var client = fixture.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);
        await FailAsync(fixture.Factory, account.Email, 5);

        await using var restarted = new AutheoWebApplicationFactory(fixture.ConnectionString, fixture.SigningKey);
        using var restartedClient = NewClient(restarted);
        var response = await TestAccounts.LoginRawAsync(restartedClient, account.Email, account.Password);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(Locked, await MessageAsync(response));
    }

    [Fact]
    public async Task Parallel_sign_ins_on_two_instances_admit_exactly_five()
    {
        using var registrar = fixture.CreateClient();
        var account = await TestAccounts.RegisterAsync(registrar);
        await using var second = new AutheoWebApplicationFactory(fixture.ConnectionString, fixture.SigningKey);
        var factories = new[] { fixture.Factory, second };
        var clients = Enumerable.Range(0, 200).Select(i => NewClient(factories[i % 2])).ToList();
        try
        {
            var answers = await Task.WhenAll(clients.Select(async c =>
            {
                var response = await TestAccounts.LoginRawAsync(c, account.Email, WrongPassword);
                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
                return await MessageAsync(response);
            }));

            Assert.Equal(5, answers.Count(m => m == Invalid));
            Assert.Equal(195, answers.Count(m => m == Locked));
        }
        finally
        {
            clients.ForEach(c => c.Dispose());
        }
    }

    [Fact]
    public async Task Unknown_and_known_emails_lock_the_same_way()
    {
        using var client = fixture.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);
        var unknown = TestAccounts.NewEmail();
        await FailAsync(fixture.Factory, account.Email, 5);
        await FailAsync(fixture.Factory, unknown, 5);

        using var knownClient = NewClient(fixture.Factory);
        using var unknownClient = NewClient(fixture.Factory);
        var known = await TestAccounts.LoginRawAsync(knownClient, account.Email, WrongPassword);
        var other = await TestAccounts.LoginRawAsync(unknownClient, unknown, WrongPassword);

        Assert.Equal(HttpStatusCode.BadRequest, known.StatusCode);
        Assert.Equal(known.StatusCode, other.StatusCode);
        Assert.Equal(Locked, await MessageAsync(known));
        Assert.Equal(Locked, await MessageAsync(other));
    }

    [Fact]
    public async Task A_successful_sign_in_deletes_the_counter_row()
    {
        using var client = fixture.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);
        await FailAsync(fixture.Factory, account.Email, 2);
        var key = account.Email.ToLowerInvariant();
        Assert.Equal(1, await fixture.ScalarAsync<long>(
            "SELECT COUNT(*) FROM login_attempts WHERE email_key = @Key", ("Key", key)));

        await TestAccounts.LoginAsync(client, account.Email, account.Password);

        Assert.Equal(0, await fixture.ScalarAsync<long>(
            "SELECT COUNT(*) FROM login_attempts WHERE email_key = @Key", ("Key", key)));
    }
}
