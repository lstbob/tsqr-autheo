using System.Net;
using System.Net.Http.Json;
using TSQR.Autheo.WebApi.Controllers.Dtos;

namespace TSQR.Autheo.IntegrationTests;

[Collection(AutheoCollection.Name)]
public sealed class LoginAndMeIntegrationTests(AutheoFixture fixture)
{
    [Fact]
    public async Task The_seeded_admin_logs_in()
    {
        using var client = fixture.CreateClient();

        var tokens = await TestAccounts.LoginAsync(client, "admin@townssquare.local", "ChangeMe!123");

        Assert.Equal("Admin", tokens.User.Role);
        Assert.False(string.IsNullOrEmpty(tokens.AccessToken));
    }

    [Fact]
    public async Task Login_stores_a_refresh_token()
    {
        using var client = fixture.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);

        var tokens = await TestAccounts.LoginAsync(client, account.Email, account.Password);

        var rows = await fixture.ScalarAsync<long>(
            "SELECT COUNT(*) FROM RefreshTokens WHERE UserId = @Id", ("Id", account.Id));
        var lastLogin = await fixture.ScalarAsync<DateTime?>(
            "SELECT LastLoginAt FROM Users WHERE Id = @Id", ("Id", account.Id));
        var storedHash = await fixture.ScalarAsync<string>(
            "SELECT TokenHash FROM RefreshTokens WHERE UserId = @Id", ("Id", account.Id));
        Assert.Equal(1, rows);
        Assert.NotNull(lastLogin);
        Assert.NotEqual(tokens.RefreshToken, storedHash);
    }

    [Fact]
    public async Task The_access_token_from_login_opens_the_profile()
    {
        using var client = fixture.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);
        var tokens = await TestAccounts.LoginAsync(client, account.Email, account.Password);

        var serviceToken = await TestAccounts.ExchangeForAutheoAsync(client, tokens.AccessToken);

        using var request = TestAccounts.Bearer(HttpMethod.Get, "/api/auth/me", serviceToken);
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var profile = await response.Content.ReadFromJsonAsync<UserInfoDto>();
        Assert.Equal(account.Id, profile!.Id);
        Assert.Equal(account.Email, profile.Email);
        Assert.Equal("Regular", profile.Role);
    }

    [Fact]
    public async Task A_wrong_password_returns_400_and_stores_no_refresh_token()
    {
        using var client = fixture.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);

        var response = await TestAccounts.LoginRawAsync(client, account.Email, "Wrong-Passw0rd");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var rows = await fixture.ScalarAsync<long>(
            "SELECT COUNT(*) FROM RefreshTokens WHERE UserId = @Id", ("Id", account.Id));
        Assert.Equal(0, rows);
    }
}
