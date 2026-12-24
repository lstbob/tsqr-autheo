using System.Net;
using System.Net.Http.Json;
using TSQR.Autheo.WebApi.Controllers.Dtos;

namespace TSQR.Autheo.IntegrationTests;

[Collection(AutheoCollection.Name)]
public sealed class AuthorisationIntegrationTests(AutheoFixture fixture)
{
    [Fact]
    public async Task A_request_to_me_with_no_token_returns_401()
    {
        using var client = fixture.CreateClient();

        var response = await client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_request_to_me_with_a_token_for_the_audience_tsqr_gateway_returns_401()
    {
        using var client = fixture.CreateClient();
        var token = fixture.Tokens.CreateUserToken(
            Guid.NewGuid(), audience: TestTokenFactory.GatewayAudience);

        using var request = TestAccounts.Bearer(HttpMethod.Get, "/api/auth/me", token);
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_request_to_me_with_a_token_signed_with_a_different_key_returns_401()
    {
        using var client = fixture.CreateClient();
        var token = TestTokenFactory.CreateWithDifferentKey(Guid.NewGuid());

        using var request = TestAccounts.Bearer(HttpMethod.Get, "/api/auth/me", token);
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_request_to_me_with_a_valid_token_signed_by_the_test_key_is_accepted()
    {
        using var client = fixture.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);
        var token = fixture.Tokens.CreateUserToken(account.Id);

        using var request = TestAccounts.Bearer(HttpMethod.Get, "/api/auth/me", token);
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Change_email_without_a_service_credential_returns_403()
    {
        using var client = fixture.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);
        var token = fixture.Tokens.CreateUserToken(account.Id);

        using var request = TestAccounts.Bearer(
            HttpMethod.Post, "/api/auth/change-email", token,
            JsonContent.Create(new ChangeEmailRequest(TestAccounts.NewEmail())));
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("X-Service-Credential", "wrong-credential")]
    [InlineData("X-Service-Credential", AutheoWebApplicationFactory.GatewayCredential)]
    [InlineData("X-Internal-Api-Key", AutheoWebApplicationFactory.IdentityCredential)]
    public async Task Change_email_without_the_identity_credential_returns_403(string header, string credential)
    {
        using var client = fixture.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);
        var token = fixture.Tokens.CreateUserToken(account.Id);

        using var request = TestAccounts.Bearer(
            HttpMethod.Post, "/api/auth/change-email", token,
            JsonContent.Create(new ChangeEmailRequest(TestAccounts.NewEmail())));
        request.Headers.Add(header, credential);
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var email = await fixture.ScalarAsync<string>(
            "SELECT Email FROM Users WHERE Id = @Id", ("Id", account.Id));
        Assert.Equal(account.Email, email);
    }

    [Fact]
    public async Task Change_email_with_the_identity_credential_changes_the_row()
    {
        using var client = fixture.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);
        var token = fixture.Tokens.CreateUserToken(account.Id);
        var newEmail = TestAccounts.NewEmail();

        using var request = TestAccounts.Bearer(
            HttpMethod.Post, "/api/auth/change-email", token,
            JsonContent.Create(new ChangeEmailRequest(newEmail)));
        request.Headers.Add("X-Service-Credential", AutheoWebApplicationFactory.IdentityCredential);
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var email = await fixture.ScalarAsync<string>(
            "SELECT Email FROM Users WHERE Id = @Id", ("Id", account.Id));
        Assert.Equal(newEmail.ToLowerInvariant(), email);
    }

    [Theory]
    [InlineData(AutheoWebApplicationFactory.GatewayCredential, "tsqr-autheo")]
    [InlineData(AutheoWebApplicationFactory.GatewayCredential, "tsqr-tool-lib")]
    [InlineData(AutheoWebApplicationFactory.IdentityCredential, "tsqr-autheo")]
    public async Task Exchange_with_an_allowed_service_credential_returns_a_token(string credential, string audience)
    {
        using var client = fixture.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);
        var tokens = await TestAccounts.LoginAsync(client, account.Email, account.Password);

        using var response = await TestAccounts.ExchangeRawAsync(client, tokens.AccessToken, audience, credential);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("X-Service-Credential", null, "tsqr-autheo")]
    [InlineData("X-Service-Credential", "wrong-credential", "tsqr-autheo")]
    [InlineData("X-Service-Credential", AutheoWebApplicationFactory.IdentityCredential, "tsqr-tool-lib")]
    [InlineData("X-Internal-Api-Key", AutheoWebApplicationFactory.GatewayCredential, "tsqr-autheo")]
    public async Task Exchange_without_an_allowed_service_credential_returns_403(
        string header, string? credential, string audience)
    {
        using var client = fixture.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);
        var tokens = await TestAccounts.LoginAsync(client, account.Email, account.Password);

        using var response = await TestAccounts.ExchangeRawAsync(
            client, tokens.AccessToken, audience, credential, header);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
