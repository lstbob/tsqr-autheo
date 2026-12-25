using System.Net;
using System.Net.Http.Json;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.WebApi.Controllers.Dtos;

namespace TSQR.Autheo.IntegrationTests;

[Collection(AutheoCollection.Name)]
public sealed class PasswordResetIntegrationTests(AutheoFixture fixture)
{
    private const string NewPassword = "Brand-New-Passw0rd";

    [Fact]
    public async Task A_password_reset_request_stores_only_the_hash_of_the_token()
    {
        using var client = fixture.CreateClient();
        var account = await fixture.RegisterAccountAsync();

        var response = await client.PostAsJsonAsync(
            "/api/auth/forgot-password", new ForgotPasswordRequest(account.Email));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var sent = Assert.Single(fixture.Factory.EmailSender.Sent, s => s.Email == account.Email);
        var hashes = await fixture.ScalarAsync<long>(
            "SELECT COUNT(*) FROM PasswordResetTokens WHERE UserId = @Id AND TokenHash = @Hash",
            ("Id", account.Id), ("Hash", PasswordResetTokenSecret.Hash(sent.Token)));
        var raw = await fixture.ScalarAsync<long>(
            "SELECT COUNT(*) FROM PasswordResetTokens WHERE TokenHash = @Raw", ("Raw", sent.Token));
        var total = await fixture.ScalarAsync<long>(
            "SELECT COUNT(*) FROM PasswordResetTokens WHERE UserId = @Id AND NOT IsUsed", ("Id", account.Id));
        Assert.Equal(1, hashes);
        Assert.Equal(0, raw);
        Assert.Equal(1, total);
    }

    [Fact]
    public async Task A_password_reset_changes_the_password()
    {
        using var client = fixture.CreateClient();
        var account = await fixture.RegisterAccountAsync();
        await client.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest(account.Email));
        var token = fixture.Factory.EmailSender.Sent.Single(s => s.Email == account.Email).Token;

        var reset = await client.PostAsJsonAsync(
            "/api/auth/reset-password", new ResetPasswordRequest(token, NewPassword));

        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        var used = await fixture.ScalarAsync<bool>(
            "SELECT IsUsed FROM PasswordResetTokens WHERE TokenHash = @Hash",
            ("Hash", PasswordResetTokenSecret.Hash(token)));
        Assert.True(used);
        var login = await TestAccounts.LoginRawAsync(client, account.Email, NewPassword);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var oldLogin = await TestAccounts.LoginRawAsync(client, account.Email, account.Password);
        Assert.Equal(HttpStatusCode.BadRequest, oldLogin.StatusCode);
    }

    [Fact]
    public async Task A_used_reset_token_is_rejected_the_second_time()
    {
        using var client = fixture.CreateClient();
        var account = await fixture.RegisterAccountAsync();
        await client.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest(account.Email));
        var token = fixture.Factory.EmailSender.Sent.Single(s => s.Email == account.Email).Token;
        (await client.PostAsJsonAsync(
            "/api/auth/reset-password", new ResetPasswordRequest(token, NewPassword))).EnsureSuccessStatusCode();

        var second = await client.PostAsJsonAsync(
            "/api/auth/reset-password", new ResetPasswordRequest(token, "Another-Passw0rd"));

        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
    }

    [Fact]
    public async Task A_password_reset_request_for_an_unknown_email_stores_no_row()
    {
        using var client = fixture.CreateClient();
        var email = TestAccounts.NewEmail();
        var before = await fixture.ScalarAsync<long>("SELECT COUNT(*) FROM PasswordResetTokens");

        var response = await client.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest(email));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain(fixture.Factory.EmailSender.Sent, s => s.Email == email);
        var after = await fixture.ScalarAsync<long>("SELECT COUNT(*) FROM PasswordResetTokens");
        Assert.Equal(before, after);
    }
}
