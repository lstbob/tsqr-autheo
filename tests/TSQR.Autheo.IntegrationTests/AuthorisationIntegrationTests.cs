using System.Net;
using System.Net.Http.Json;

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
        var account = await fixture.RegisterAccountAsync();
        var token = fixture.Tokens.CreateUserToken(account.Id);

        using var request = TestAccounts.Bearer(HttpMethod.Get, "/api/auth/me", token);
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/auth/change-email")]
    [InlineData("/api/auth/register")]
    public async Task An_endpoint_that_identity_owns_now_does_not_exist(string path)
    {
        using var client = fixture.CreateClient();
        var account = await fixture.RegisterAccountAsync();

        using var request = TestAccounts.Bearer(
            HttpMethod.Post, path, fixture.Tokens.CreateUserToken(account.Id),
            JsonContent.Create(new { email = TestAccounts.NewEmail(), fullName = "Ada Lovelace" }));
        request.Headers.Add("X-Service-Credential", AutheoWebApplicationFactory.GatewayCredential);
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData(AutheoWebApplicationFactory.GatewayCredential, "tsqr-autheo")]
    [InlineData(AutheoWebApplicationFactory.GatewayCredential, "tsqr-tool-lib")]
    public async Task Exchange_with_an_allowed_service_credential_returns_a_token(string credential, string audience)
    {
        using var client = fixture.CreateClient();
        var account = await fixture.RegisterAccountAsync();
        var tokens = await TestAccounts.LoginAsync(client, account.Email, account.Password);

        using var response = await TestAccounts.ExchangeRawAsync(client, tokens.AccessToken, audience, credential);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("X-Service-Credential", null, "tsqr-autheo")]
    [InlineData("X-Service-Credential", "wrong-credential", "tsqr-autheo")]
    [InlineData("X-Internal-Api-Key", AutheoWebApplicationFactory.GatewayCredential, "tsqr-autheo")]
    public async Task Exchange_without_an_allowed_service_credential_returns_403(
        string header, string? credential, string audience)
    {
        using var client = fixture.CreateClient();
        var account = await fixture.RegisterAccountAsync();
        var tokens = await TestAccounts.LoginAsync(client, account.Email, account.Password);

        using var response = await TestAccounts.ExchangeRawAsync(
            client, tokens.AccessToken, audience, credential, header);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
