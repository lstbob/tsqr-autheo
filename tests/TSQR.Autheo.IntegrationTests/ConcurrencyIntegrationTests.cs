using System.Net;
using System.Text.Json;
using TSQR.Autheo.Domain;
using TSQR.Autheo.Infrastructure.Dapper;
using TSQR.Autheo.Infrastructure.Dapper.Repositories;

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
        fixture.Factory.StaleRow.TargetUserId = account.Id;
        try
        {
            var response = await TestAccounts.LoginRawAsync(client, account.Email, account.Password);

            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.EndsWith("json", response.Content.Headers.ContentType?.MediaType);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("Users", body.RootElement.GetProperty("entity").GetString());
            var stored = await fixture.ScalarAsync<string>(
                "SELECT FullName FROM Users WHERE Id = @Id", ("Id", account.Id));
            Assert.Equal(fixture.Factory.StaleRow.ChangedFullName, stored);
            var tokens = await fixture.ScalarAsync<long>(
                "SELECT COUNT(*) FROM RefreshTokens WHERE UserId = @Id", ("Id", account.Id));
            Assert.Equal(0, tokens);
        }
        finally
        {
            fixture.Factory.StaleRow.TargetUserId = null;
        }
    }
}
