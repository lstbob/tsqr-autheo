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
    public async Task Change_email_without_the_internal_api_key_returns_403()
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

    [Fact]
    public async Task Change_email_with_a_wrong_internal_api_key_returns_403()
    {
        using var client = fixture.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);
        var token = fixture.Tokens.CreateUserToken(account.Id);

        using var request = TestAccounts.Bearer(
            HttpMethod.Post, "/api/auth/change-email", token,
            JsonContent.Create(new ChangeEmailRequest(TestAccounts.NewEmail())));
        request.Headers.Add("X-Internal-Api-Key", "wrong-key");
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var email = await fixture.ScalarAsync<string>(
            "SELECT Email FROM Users WHERE Id = @Id", ("Id", account.Id));
        Assert.Equal(account.Email, email);
    }

    [Fact]
    public async Task Change_email_with_the_right_internal_api_key_changes_the_row()
    {
        using var client = fixture.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);
        var token = fixture.Tokens.CreateUserToken(account.Id);
        var newEmail = TestAccounts.NewEmail();

        using var request = TestAccounts.Bearer(
            HttpMethod.Post, "/api/auth/change-email", token,
            JsonContent.Create(new ChangeEmailRequest(newEmail)));
        request.Headers.Add("X-Internal-Api-Key", AutheoWebApplicationFactory.InternalApiKey);
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var email = await fixture.ScalarAsync<string>(
            "SELECT Email FROM Users WHERE Id = @Id", ("Id", account.Id));
        Assert.Equal(newEmail.ToLowerInvariant(), email);
    }
}
