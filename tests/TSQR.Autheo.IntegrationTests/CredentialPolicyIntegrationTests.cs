using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.WebApi.Controllers.Dtos;

namespace TSQR.Autheo.IntegrationTests;

[Collection(AutheoCollection.Name)]
public sealed class CredentialPolicyIntegrationTests(AutheoFixture fixture)
{
    private const string NewPassword = "Brand-New-Passw0rd";

    [Fact]
    public async Task Login_with_a_legacy_hash_stores_a_600000_iteration_hash()
    {
        using var client = fixture.CreateClient();
        var email = TestAccounts.NewEmail();
        var salt = System.Security.Cryptography.RandomNumberGenerator.GetBytes(16);
        var legacy = Microsoft.AspNetCore.Cryptography.KeyDerivation.KeyDerivation.Pbkdf2(
            TestAccounts.Password, salt,
            Microsoft.AspNetCore.Cryptography.KeyDerivation.KeyDerivationPrf.HMACSHA256, 100_000, 32);
        var legacyHash = $"100000.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(legacy)}";
        await fixture.ExecuteAsync(
            @"INSERT INTO Users (Id, Email, PasswordHash, FullName, RoleName)
              VALUES (@Id, @Email, @Hash, 'Legacy User', 'Regular')",
            ("Id", Guid.NewGuid()), ("Email", email), ("Hash", legacyHash));

        var first = await TestAccounts.LoginRawAsync(client, email, TestAccounts.Password);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var stored = await fixture.ScalarAsync<string>(
            "SELECT PasswordHash FROM Users WHERE Email = @Email", ("Email", email));
        Assert.StartsWith("600000.", stored);
        var second = await TestAccounts.LoginRawAsync(client, email, TestAccounts.Password);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
    }

    [Fact]
    public async Task Password_reset_revokes_existing_refresh_tokens()
    {
        using var client = fixture.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);
        var tokens = await TestAccounts.LoginAsync(client, account.Email, account.Password);
        await client.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest(account.Email));
        var resetToken = fixture.Factory.EmailSender.Sent.Single(s => s.Email == account.Email).Token;

        var reset = await client.PostAsJsonAsync(
            "/api/auth/reset-password", new ResetPasswordRequest(resetToken, NewPassword));

        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        var refresh = await TestAccounts.RefreshRawAsync(client, tokens.RefreshToken);
        Assert.Equal(HttpStatusCode.BadRequest, refresh.StatusCode);
        var active = await fixture.ScalarAsync<long>(
            "SELECT COUNT(*) FROM RefreshTokens WHERE UserId = @Id AND RevokedAt IS NULL", ("Id", account.Id));
        Assert.Equal(0, active);
    }

    [Fact]
    public async Task Password_change_revokes_existing_refresh_tokens()
    {
        using var client = fixture.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);
        var tokens = await TestAccounts.LoginAsync(client, account.Email, account.Password);
        var serviceToken = await TestAccounts.ExchangeForAutheoAsync(client, tokens.AccessToken);
        using var request = TestAccounts.Bearer(
            HttpMethod.Post, "/api/auth/change-password", serviceToken,
            JsonContent.Create(new ChangePasswordRequest(account.Password, NewPassword)));

        var change = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, change.StatusCode);
        var refresh = await TestAccounts.RefreshRawAsync(client, tokens.RefreshToken);
        Assert.Equal(HttpStatusCode.BadRequest, refresh.StatusCode);
    }

    [Fact]
    public async Task Five_failed_logins_lock_the_account()
    {
        using var client = fixture.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);
        for (var i = 0; i < 5; i++)
        {
            using var attacker = fixture.CreateClient();
            var failed = await TestAccounts.LoginRawAsync(attacker, account.Email, "Wrong-Passw0rd-99");
            Assert.Equal(HttpStatusCode.BadRequest, failed.StatusCode);
        }

        using var legitimate = fixture.CreateClient();
        var locked = await TestAccounts.LoginRawAsync(legitimate, account.Email, account.Password);

        Assert.Equal(HttpStatusCode.BadRequest, locked.StatusCode);
        using var body = JsonDocument.Parse(await locked.Content.ReadAsStringAsync());
        Assert.Equal("AccountLocked", body.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Registration_with_a_short_password_returns_400()
    {
        using var client = fixture.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest(TestAccounts.NewEmail(), "Short-Pass1", "Short Password"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
