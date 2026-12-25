using System.Net;
using System.Net.Http.Json;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.WebApi.Controllers.Dtos;

namespace TSQR.Autheo.IntegrationTests;

[Collection(AutheoCollection.Name)]
public sealed class CredentialPolicyIntegrationTests(AutheoFixture fixture)
{
    private const string NewPassword = "Correct-Horse-42";

    [Fact]
    public async Task Login_RehashesLegacyHashInDatabase()
    {
        var email = TestAccounts.NewEmail();
        var id = Guid.NewGuid();
        await fixture.ExecuteAsync(
            """
            INSERT INTO Users (Id, Email, PasswordHash, FullName, RoleName, IsActive, IsEmailConfirmed, CreatedAt, UpdatedAt, LastLoginAt)
            VALUES (@Id, @Email, @Hash, 'Legacy User', 'Regular', TRUE, TRUE, now(), now(), NULL)
            """,
            ("Id", id),
            ("Email", email),
            ("Hash", new Pbkdf2PasswordHasher(100_000).Hash(TestAccounts.Password)));
        using var client = fixture.CreateClient();

        var response = await TestAccounts.LoginRawAsync(client, email, TestAccounts.Password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var stored = await fixture.ScalarAsync<string>(
            "SELECT PasswordHash FROM Users WHERE Id = @Id", ("Id", id));
        Assert.StartsWith("600000.", stored);
        Assert.True(new Pbkdf2PasswordHasher().Verify(TestAccounts.Password, stored!));
        var again = await TestAccounts.LoginRawAsync(client, email, TestAccounts.Password);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
    }

    [Fact]
    public async Task Lockout_AppliesPerAccountAcrossClientAddresses()
    {
        using var setup = fixture.CreateClient();
        var account = await fixture.RegisterAccountAsync();
        using var attacker = fixture.CreateClient();
        for (var i = 0; i < 5; i++)
        {
            var failed = await TestAccounts.LoginRawAsync(attacker, account.Email, "Wrong-Password-99");
            Assert.Equal(HttpStatusCode.BadRequest, failed.StatusCode);
        }

        using var other = fixture.CreateClient();
        var response = await TestAccounts.LoginRawAsync(other, account.Email, account.Password);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("Too many failed sign-in attempts. Try again later.", error!.Message);
    }

    [Fact]
    public async Task ResetPassword_RevokesAllRefreshTokens()
    {
        using var client = fixture.CreateClient();
        var account = await fixture.RegisterAccountAsync();
        var first = await TestAccounts.LoginAsync(client, account.Email, account.Password);
        await TestAccounts.LoginAsync(client, account.Email, account.Password);
        await client.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest(account.Email));
        var token = fixture.Factory.EmailSender.Sent.Single(s => s.Email == account.Email).Token;

        var reset = await client.PostAsJsonAsync(
            "/api/auth/reset-password", new ResetPasswordRequest(token, NewPassword));

        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        await AssertAllRevokedAsync(account.Id);
        var refresh = await TestAccounts.RefreshRawAsync(client, first.RefreshToken);
        Assert.Equal(HttpStatusCode.BadRequest, refresh.StatusCode);
    }

    [Fact]
    public async Task ChangePassword_RevokesAllRefreshTokens()
    {
        using var client = fixture.CreateClient();
        var account = await fixture.RegisterAccountAsync();
        var first = await TestAccounts.LoginAsync(client, account.Email, account.Password);
        await TestAccounts.LoginAsync(client, account.Email, account.Password);

        var serviceToken = await TestAccounts.ExchangeForAutheoAsync(client, first.AccessToken);
        using var request = TestAccounts.Bearer(
            HttpMethod.Post, "/api/auth/change-password", serviceToken,
            JsonContent.Create(new ChangePasswordRequest(account.Password, NewPassword)));
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await AssertAllRevokedAsync(account.Id);
        var refresh = await TestAccounts.RefreshRawAsync(client, first.RefreshToken);
        Assert.Equal(HttpStatusCode.BadRequest, refresh.StatusCode);
    }

    [Fact]
    public async Task First_password_with_eleven_characters_returns_400_and_keeps_the_link()
    {
        using var client = fixture.CreateClient();
        var email = TestAccounts.NewEmail();
        (await TestAccounts.RegisterRawAsync(client, email)).EnsureSuccessStatusCode();
        var link = fixture.Factory.EmailSender.RegistrationLinks.Single(s => s.Email == email);

        var response = await TestAccounts.SetPasswordRawAsync(client, link.Token, "Abcdefgh-12");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("Password must be at least 12 characters.", error!.Message);
        var retry = await TestAccounts.SetPasswordRawAsync(client, link.Token, NewPassword);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
    }

    private async Task AssertAllRevokedAsync(Guid userId)
    {
        var total = await fixture.ScalarAsync<long>(
            "SELECT COUNT(*) FROM RefreshTokens WHERE UserId = @Id", ("Id", userId));
        var active = await fixture.ScalarAsync<long>(
            "SELECT COUNT(*) FROM RefreshTokens WHERE UserId = @Id AND RevokedAt IS NULL", ("Id", userId));
        Assert.True(total >= 2);
        Assert.Equal(0, active);
    }
}
