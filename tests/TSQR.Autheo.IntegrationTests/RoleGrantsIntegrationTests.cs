using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using TSQR.Autheo.WebApi.Controllers.Dtos;

namespace TSQR.Autheo.IntegrationTests;

[Collection(AutheoCollection.Name)]
public sealed class RoleGrantsIntegrationTests : IDisposable
{
    private readonly AutheoFixture _fixture;
    private readonly AutheoWebApplicationFactory _factory;

    public RoleGrantsIntegrationTests(AutheoFixture fixture)
    {
        _fixture = fixture;
        _factory = new AutheoWebApplicationFactory(
            fixture.ConnectionString, fixture.SigningKey, useRoleGrants: true);
    }

    public void Dispose() => _factory.Dispose();

    private static string[] Permissions(string accessToken) =>
        new JwtSecurityTokenHandler().ReadJwtToken(accessToken).Claims
            .Where(c => c.Type == "permission").Select(c => c.Value).OrderBy(v => v, StringComparer.Ordinal).ToArray();

    private static string RoleClaim(string accessToken) =>
        new JwtSecurityTokenHandler().ReadJwtToken(accessToken).Claims.Single(c => c.Type == "role").Value;

    [Fact]
    public async Task Login_TwoCommunities_TokensCarryDifferentPermissions()
    {
        using var client = _factory.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);
        _factory.IdentityGrants.Set(account.Id, 7, new StubGrant(7, "LocationCoordinator", ["tools.manage"]));
        _factory.IdentityGrants.Set(account.Id, 8, new StubGrant(8, "Regular", ["reservations.self_service"]));

        _factory.CommunityResolver.CommunityId = 7;
        var first = await TestAccounts.LoginAsync(client, account.Email, account.Password);
        _factory.CommunityResolver.CommunityId = 8;
        var second = await TestAccounts.LoginAsync(client, account.Email, account.Password);
        _factory.CommunityResolver.CommunityId = null;

        Assert.Equal(["tools.manage"], Permissions(first.AccessToken));
        Assert.Equal("LocationCoordinator", RoleClaim(first.AccessToken));
        Assert.Equal("LocationCoordinator", first.User.Role);
        Assert.Equal(["reservations.self_service"], Permissions(second.AccessToken));
        Assert.Equal("Regular", RoleClaim(second.AccessToken));
        Assert.Equal("Regular", second.User.Role);
        Assert.Contains(
            _factory.IdentityGrants.Requests,
            r => r.RequestUri!.PathAndQuery == $"/internal/users/{account.Id}/grants?communityId=7"
                 && r.Headers.GetValues("X-Internal-Api-Key").Single() == AutheoWebApplicationFactory.IdentityGrantsKey);
    }

    [Fact]
    public async Task Login_IdentityFails_Returns503()
    {
        using var client = _factory.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);
        _factory.IdentityGrants.Fail = true;
        try
        {
            var response = await TestAccounts.LoginRawAsync(client, account.Email, account.Password);

            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
            Assert.Equal("identity_unavailable", error!.Code);
        }
        finally
        {
            _factory.IdentityGrants.Fail = false;
        }
    }

    [Fact]
    public async Task Refresh_IdentityFails_Returns503AndOldRefreshTokenStillWorks()
    {
        using var client = _factory.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);
        var tokens = await TestAccounts.LoginAsync(client, account.Email, account.Password);

        _factory.IdentityGrants.Fail = true;
        try
        {
            var failed = await TestAccounts.RefreshRawAsync(client, tokens.RefreshToken);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.StatusCode);
            var error = await failed.Content.ReadFromJsonAsync<ErrorResponse>();
            Assert.Equal("identity_unavailable", error!.Code);
        }
        finally
        {
            _factory.IdentityGrants.Fail = false;
        }

        var retry = await TestAccounts.RefreshRawAsync(client, tokens.RefreshToken);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
    }

    [Fact]
    public async Task Refresh_AfterPermissionRemovedInIdentity_TokenLacksPermission()
    {
        using var client = _factory.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);
        _factory.CommunityResolver.CommunityId = 7;
        try
        {
            _factory.IdentityGrants.Set(
                account.Id, 7, new StubGrant(7, "LocationCoordinator", ["tools.manage", "reservations.self_service"]));
            var tokens = await TestAccounts.LoginAsync(client, account.Email, account.Password);
            Assert.Contains("tools.manage", Permissions(tokens.AccessToken));

            _factory.IdentityGrants.Set(
                account.Id, 7, new StubGrant(7, "LocationCoordinator", ["reservations.self_service"]));
            var response = await TestAccounts.RefreshRawAsync(client, tokens.RefreshToken);
            response.EnsureSuccessStatusCode();
            var refreshed = await response.Content.ReadFromJsonAsync<AuthTokenResponseDto>();

            Assert.DoesNotContain("tools.manage", Permissions(refreshed!.AccessToken));
            Assert.Contains("reservations.self_service", Permissions(refreshed.AccessToken));
        }
        finally
        {
            _factory.CommunityResolver.CommunityId = null;
        }
    }

    [Fact]
    public async Task SwitchOff_TokenKeepsLegacyPermissions()
    {
        using var client = _fixture.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);

        var tokens = await TestAccounts.LoginAsync(client, account.Email, account.Password);

        Assert.Equal("Regular", RoleClaim(tokens.AccessToken));
        Assert.Contains("reservations.self-service", Permissions(tokens.AccessToken));
    }
}
