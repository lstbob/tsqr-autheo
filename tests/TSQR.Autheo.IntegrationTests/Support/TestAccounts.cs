using System.Net.Http.Headers;
using System.Net.Http.Json;
using TSQR.Autheo.WebApi.Controllers.Dtos;

namespace TSQR.Autheo.IntegrationTests;

public sealed record TestAccount(Guid Id, string Email, string Password);

public static class TestAccounts
{
    public const string Password = "Integr@tion-1";

    public const string AdminEmail = "integration-admin@integration.test";

    public static string NewEmail() => $"{Guid.NewGuid():N}@integration.test";

    public static Task<HttpResponseMessage> RegisterRawAsync(HttpClient client, string email) =>
        client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(email, "Integration User"));

    public static Task<HttpResponseMessage> SetPasswordRawAsync(HttpClient client, string token, string password) =>
        client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest(token, password));

    public static Task<HttpResponseMessage> LoginRawAsync(HttpClient client, string email, string password) =>
        client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));

    public static async Task<AuthTokenResponseDto> LoginAsync(HttpClient client, string email, string password)
    {
        var response = await LoginRawAsync(client, email, password);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthTokenResponseDto>())!;
    }

    public static Task<HttpResponseMessage> RefreshRawAsync(HttpClient client, string refreshToken) =>
        client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(refreshToken));

    public static async Task<string> ExchangeForAutheoAsync(HttpClient client, string userAccessToken)
    {
        using var response = await ExchangeRawAsync(
            client, userAccessToken, TestTokenFactory.AutheoAudience, AutheoWebApplicationFactory.GatewayCredential);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ExchangeTokenResponse>())!.AccessToken;
    }

    public static async Task<HttpResponseMessage> ExchangeRawAsync(
        HttpClient client,
        string userAccessToken,
        string audience,
        string? credential,
        string header = "X-Service-Credential")
    {
        using var request = Bearer(
            HttpMethod.Post, "/internal/auth/exchange", userAccessToken,
            JsonContent.Create(new ExchangeTokenRequest(audience)));
        if (credential is not null)
            request.Headers.Add(header, credential);
        return await client.SendAsync(request);
    }

    public static HttpRequestMessage Bearer(HttpMethod method, string uri, string? token, HttpContent? content = null)
    {
        var request = new HttpRequestMessage(method, uri) { Content = content };
        if (token is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }
}
