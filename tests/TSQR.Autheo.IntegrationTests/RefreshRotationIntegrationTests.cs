using System.Net;
using System.Net.Http.Json;
using TSQR.Autheo.Application.Commands;
using TSQR.Autheo.WebApi.Controllers.Dtos;

namespace TSQR.Autheo.IntegrationTests;

[Collection(AutheoCollection.Name)]
public sealed class RefreshRotationIntegrationTests(AutheoFixture fixture)
{
    [Fact]
    public async Task Refresh_returns_a_new_pair_and_links_the_old_row_to_its_replacement()
    {
        using var client = fixture.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);
        var first = await TestAccounts.LoginAsync(client, account.Email, account.Password);

        var response = await TestAccounts.RefreshRawAsync(client, first.RefreshToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var second = await response.Content.ReadFromJsonAsync<AuthTokenResponseDto>();
        Assert.NotEqual(first.RefreshToken, second!.RefreshToken);
        var oldHash = RefreshHandler.HashToken(first.RefreshToken);
        var replacedBy = await fixture.ScalarAsync<string>(
            "SELECT ReplacedByTokenHash FROM RefreshTokens WHERE TokenHash = @Hash", ("Hash", oldHash));
        var revokedAt = await fixture.ScalarAsync<DateTime?>(
            "SELECT RevokedAt FROM RefreshTokens WHERE TokenHash = @Hash", ("Hash", oldHash));
        Assert.Equal(RefreshHandler.HashToken(second.RefreshToken), replacedBy);
        Assert.NotNull(revokedAt);
    }

    [Fact]
    public async Task Reuse_of_a_rotated_refresh_token_is_rejected()
    {
        using var client = fixture.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);
        var first = await TestAccounts.LoginAsync(client, account.Email, account.Password);
        var rotated = await TestAccounts.RefreshRawAsync(client, first.RefreshToken);
        rotated.EnsureSuccessStatusCode();
        var second = await rotated.Content.ReadFromJsonAsync<AuthTokenResponseDto>();
        var descendantHash = RefreshHandler.HashToken(second!.RefreshToken);

        var reuse = await TestAccounts.RefreshRawAsync(client, first.RefreshToken);

        Assert.Equal(HttpStatusCode.BadRequest, reuse.StatusCode);
        var descendantReuse = await fixture.ScalarAsync<bool?>(
            "SELECT RevokedReasonIsReuse FROM RefreshTokens WHERE TokenHash = @Hash", ("Hash", descendantHash));
        var descendantRevokedAt = await fixture.ScalarAsync<DateTime?>(
            "SELECT RevokedAt FROM RefreshTokens WHERE TokenHash = @Hash", ("Hash", descendantHash));
        Assert.True(descendantReuse);
        Assert.NotNull(descendantRevokedAt);
    }

    [Fact]
    public async Task Revoke_with_a_valid_access_token_revokes_the_refresh_token()
    {
        using var client = fixture.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);
        var tokens = await TestAccounts.LoginAsync(client, account.Email, account.Password);

        var serviceToken = await TestAccounts.ExchangeForAutheoAsync(client, tokens.AccessToken);

        using var request = TestAccounts.Bearer(
            HttpMethod.Post, "/api/auth/revoke", serviceToken,
            JsonContent.Create(new RevokeRequest(tokens.RefreshToken)));
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var revokedAt = await fixture.ScalarAsync<DateTime?>(
            "SELECT RevokedAt FROM RefreshTokens WHERE TokenHash = @Hash",
            ("Hash", RefreshHandler.HashToken(tokens.RefreshToken)));
        Assert.NotNull(revokedAt);
    }
}
