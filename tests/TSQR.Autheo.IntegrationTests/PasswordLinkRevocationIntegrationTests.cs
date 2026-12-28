using System.Net;
using System.Net.Http.Json;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.WebApi.Controllers.Dtos;
using static TSQR.Autheo.IntegrationTests.MembershipEvents;

namespace TSQR.Autheo.IntegrationTests;

[Collection(AutheoCollection.Name)]
public sealed class PasswordLinkRevocationIntegrationTests(AutheoFixture fixture)
{
    private const string NewPassword = "dummy-New-Passw0rd-42";

    private async Task<string> RequestLinkAsync(HttpClient client, TestAccount account)
    {
        var before = fixture.Factory.EmailSender.Sent.Count(s => s.Email == account.Email);
        (await client.PostAsJsonAsync(
            "/api/auth/forgot-password", new ForgotPasswordRequest(account.Email))).EnsureSuccessStatusCode();
        var sent = fixture.Factory.EmailSender.Sent.Where(s => s.Email == account.Email).ToList();
        Assert.Equal(before + 1, sent.Count);
        return sent.Last().Token;
    }

    private async Task<string> RequestLinkAsync(HttpClient client, string email)
    {
        (await client.PostAsJsonAsync(
            "/api/auth/forgot-password", new ForgotPasswordRequest(email))).EnsureSuccessStatusCode();
        return fixture.Factory.EmailSender.Sent.Last(s => s.Email == email).Token;
    }

    private Task<HttpResponseMessage> ResetAsync(HttpClient client, string token) =>
        client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest(token, NewPassword));

    private Task<bool> IsUsed(string token) =>
        fixture.ScalarAsync<bool>(
            "SELECT IsUsed FROM PasswordResetTokens WHERE TokenHash = @Hash",
            ("Hash", PasswordResetTokenSecret.Hash(token)));

    [Fact]
    public async Task Reset_password_with_a_link_from_before_UserEmailChanged_returns_400()
    {
        using var client = fixture.CreateClient();
        var account = await fixture.RegisterAccountAsync();
        var oldToken = await RequestLinkAsync(client, account);
        var newEmail = TestAccounts.NewEmail().ToLowerInvariant();

        await HandleAsync(fixture.ProjectionFactory, EmailChanged(account.Id, newEmail, 1));

        Assert.Equal(HttpStatusCode.BadRequest, (await ResetAsync(client, oldToken)).StatusCode);
        Assert.True(await IsUsed(oldToken));
        var fresh = await RequestLinkAsync(client, newEmail);
        Assert.Equal(HttpStatusCode.OK, (await ResetAsync(client, fresh)).StatusCode);
    }

    [Fact]
    public async Task Reset_password_with_a_link_from_before_change_email_returns_400()
    {
        using var client = fixture.CreateClient();
        var account = await fixture.RegisterAccountAsync();
        var oldToken = await RequestLinkAsync(client, account);
        var newEmail = TestAccounts.NewEmail().ToLowerInvariant();

        using var request = TestAccounts.Bearer(
            HttpMethod.Post, "/api/auth/change-email", fixture.Tokens.CreateUserToken(account.Id),
            JsonContent.Create(new ChangeEmailRequest(newEmail)));
        request.Headers.Add("X-Service-Credential", AutheoWebApplicationFactory.IdentityCredential);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(request)).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await ResetAsync(client, oldToken)).StatusCode);
        Assert.True(await IsUsed(oldToken));
        var fresh = await RequestLinkAsync(client, newEmail);
        Assert.Equal(HttpStatusCode.OK, (await ResetAsync(client, fresh)).StatusCode);
    }

    [Fact]
    public async Task A_rejected_UserEmailChanged_keeps_the_open_link_valid()
    {
        using var client = fixture.CreateClient();
        var account = await fixture.RegisterAccountAsync();
        var other = await fixture.RegisterAccountAsync();
        var token = await RequestLinkAsync(client, account);

        await HandleAsync(fixture.ProjectionFactory, EmailChanged(account.Id, other.Email, 1));

        Assert.False(await IsUsed(token));
        Assert.Equal(HttpStatusCode.OK, (await ResetAsync(client, token)).StatusCode);
    }
}
