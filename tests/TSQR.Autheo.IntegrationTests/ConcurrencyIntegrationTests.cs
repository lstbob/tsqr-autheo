using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TSQR.Autheo.Domain;
using TSQR.Autheo.Infrastructure.Dapper;
using TSQR.Autheo.Infrastructure.Dapper.Repositories;
using TSQR.Autheo.WebApi.Controllers.Dtos;

namespace TSQR.Autheo.IntegrationTests;

[Collection(AutheoCollection.Name)]
public sealed class ConcurrencyIntegrationTests(AutheoFixture fixture)
{
    [Fact]
    public async Task A_stale_row_version_throws_a_conflict_and_keeps_the_first_change()
    {
        using var client = fixture.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);
        using var firstUow = new DapperUnitOfWork(fixture.ConnectionString);
        using var secondUow = new DapperUnitOfWork(fixture.ConnectionString);
        var first = new UserRepository(firstUow);
        var second = new UserRepository(secondUow);
        var firstCopy = await first.GetByIdAsync(new UserId(account.Id));
        var secondCopy = await second.GetByIdAsync(new UserId(account.Id));
        Assert.NotNull(firstCopy);
        Assert.NotNull(secondCopy);
        Assert.True(firstCopy.ChangePassword("first-change-hash").IsSuccess);
        Assert.True(secondCopy.ChangePassword("second-change-hash").IsSuccess);

        await first.UpdateAsync(firstCopy);
        await firstUow.SaveChangesAsync();
        var exception = await Assert.ThrowsAsync<ConcurrencyConflictException>(
            () => second.UpdateAsync(secondCopy));

        Assert.Equal("Users", exception.EntityName);
        var stored = await fixture.ScalarAsync<string>(
            "SELECT PasswordHash FROM Users WHERE Id = @Id", ("Id", account.Id));
        Assert.Equal("first-change-hash", stored);
    }

    [Fact]
    public async Task A_stale_row_version_gives_a_conflict()
    {
        using var client = fixture.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);
        var tokens = await TestAccounts.LoginAsync(client, account.Email, account.Password);
        var serviceToken = await TestAccounts.ExchangeForAutheoAsync(client, tokens.AccessToken);
        fixture.Factory.StaleRow.TargetUserId = account.Id;
        try
        {
            using var request = TestAccounts.Bearer(
                HttpMethod.Post, "/api/auth/change-password", serviceToken,
                JsonContent.Create(new ChangePasswordRequest(account.Password, "Changed-Passw0rd-42")));
            var response = await client.SendAsync(request);

            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.EndsWith("json", response.Content.Headers.ContentType?.MediaType);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("Users", body.RootElement.GetProperty("entity").GetString());
            var stored = await fixture.ScalarAsync<string>(
                "SELECT FullName FROM Users WHERE Id = @Id", ("Id", account.Id));
            Assert.Equal(fixture.Factory.StaleRow.ChangedFullName, stored);
            var login = await TestAccounts.LoginRawAsync(client, account.Email, account.Password);
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }
        finally
        {
            fixture.Factory.StaleRow.TargetUserId = null;
        }
    }

    [Fact]
    public async Task Four_parallel_logins_of_one_user_all_return_200()
    {
        using var client = fixture.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);

        var responses = await Task.WhenAll(Enumerable.Range(0, 4)
            .Select(_ => TestAccounts.LoginRawAsync(client, account.Email, account.Password)));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        var pairs = await Task.WhenAll(responses.Select(
            r => r.Content.ReadFromJsonAsync<AuthTokenResponseDto>()));
        Assert.All(pairs, p =>
        {
            Assert.False(string.IsNullOrEmpty(p!.AccessToken));
            Assert.False(string.IsNullOrEmpty(p.RefreshToken));
        });
        Assert.Equal(4, pairs.Select(p => p!.RefreshToken).Distinct().Count());
        var lastLogin = await fixture.ScalarAsync<DateTime?>(
            "SELECT LastLoginAt FROM Users WHERE Id = @Id", ("Id", account.Id));
        Assert.NotNull(lastLogin);
    }

    [Fact]
    public async Task A_login_ignores_a_stale_row_version_and_keeps_a_concurrent_change()
    {
        using var client = fixture.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);
        fixture.Factory.StaleRow.TargetUserId = account.Id;
        try
        {
            var response = await TestAccounts.LoginRawAsync(client, account.Email, account.Password);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
        finally
        {
            fixture.Factory.StaleRow.TargetUserId = null;
        }

        var name = await fixture.ScalarAsync<string>(
            "SELECT FullName FROM Users WHERE Id = @Id", ("Id", account.Id));
        Assert.Equal(fixture.Factory.StaleRow.ChangedFullName, name);
        var lastLogin = await fixture.ScalarAsync<DateTime?>(
            "SELECT LastLoginAt FROM Users WHERE Id = @Id", ("Id", account.Id));
        Assert.NotNull(lastLogin);
    }

    [Fact]
    public async Task RecordLoginAsync_keeps_a_change_made_after_the_row_was_read()
    {
        using var client = fixture.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);
        using var uow = new DapperUnitOfWork(fixture.ConnectionString);
        var repository = new UserRepository(uow);
        var copy = await repository.GetByIdAsync(new UserId(account.Id));
        Assert.NotNull(copy);
        await fixture.ExecuteAsync(
            "UPDATE Users SET FullName = 'Changed elsewhere' WHERE Id = @Id", ("Id", account.Id));

        await repository.RecordLoginAsync(copy.Id, DateTime.UtcNow);
        await uow.SaveChangesAsync();

        var name = await fixture.ScalarAsync<string>(
            "SELECT FullName FROM Users WHERE Id = @Id", ("Id", account.Id));
        Assert.Equal("Changed elsewhere", name);
        var lastLogin = await fixture.ScalarAsync<DateTime?>(
            "SELECT LastLoginAt FROM Users WHERE Id = @Id", ("Id", account.Id));
        Assert.NotNull(lastLogin);
    }

    [Fact]
    public async Task A_rehash_loses_to_a_concurrent_password_change_and_keeps_the_newer_hash()
    {
        using var client = fixture.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);
        using var uow = new DapperUnitOfWork(fixture.ConnectionString);
        var repository = new UserRepository(uow);
        var copy = await repository.GetByIdAsync(new UserId(account.Id));
        Assert.NotNull(copy);
        var verified = copy.PasswordHash;
        await fixture.ExecuteAsync(
            "UPDATE Users SET PasswordHash = 'newer-hash' WHERE Id = @Id", ("Id", account.Id));

        var changed = await repository.TryRehashPasswordAsync(
            copy.Id, verified, "rehashed", DateTime.UtcNow);
        await uow.SaveChangesAsync();

        Assert.False(changed);
        var stored = await fixture.ScalarAsync<string>(
            "SELECT PasswordHash FROM Users WHERE Id = @Id", ("Id", account.Id));
        Assert.Equal("newer-hash", stored);
    }

    [Fact]
    public async Task TryRehashPasswordAsync_replaces_the_hash_that_was_verified()
    {
        using var client = fixture.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);
        using var uow = new DapperUnitOfWork(fixture.ConnectionString);
        var repository = new UserRepository(uow);
        var copy = await repository.GetByIdAsync(new UserId(account.Id));
        Assert.NotNull(copy);

        var changed = await repository.TryRehashPasswordAsync(
            copy.Id, copy.PasswordHash, "rehashed", DateTime.UtcNow);
        await uow.SaveChangesAsync();

        Assert.True(changed);
        var stored = await fixture.ScalarAsync<string>(
            "SELECT PasswordHash FROM Users WHERE Id = @Id", ("Id", account.Id));
        Assert.Equal("rehashed", stored);
    }

    [Fact]
    public async Task Failed_sign_ins_still_lock_the_account_after_parallel_logins()
    {
        using var client = fixture.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);
        await Task.WhenAll(Enumerable.Range(0, 2).Select(async _ =>
        {
            using var parallel = fixture.CreateClient();
            return await TestAccounts.LoginRawAsync(parallel, account.Email, account.Password);
        }));

        for (var i = 0; i < 5; i++)
        {
            using var other = fixture.CreateClient();
            var wrong = await TestAccounts.LoginRawAsync(other, account.Email, "Wrong-Passw0rd-99");
            Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        }

        using var last = fixture.CreateClient();
        var locked = await TestAccounts.LoginRawAsync(last, account.Email, account.Password);
        Assert.Contains("Too many failed sign-in attempts", await locked.Content.ReadAsStringAsync());
    }
}
