using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Json;
using TSQR.Autheo.WebApi.Controllers.Dtos;
using static TSQR.Autheo.IntegrationTests.MembershipEvents;

namespace TSQR.Autheo.IntegrationTests;

[Collection(AutheoCollection.Name)]
public sealed class CommunityClaimIntegrationTests(AutheoFixture fixture)
{
    private AutheoWebApplicationFactory Factory => fixture.ProjectionFactory;

    private static string? CommunityClaim(string accessToken) =>
        new JwtSecurityTokenHandler().ReadJwtToken(accessToken).Claims
            .SingleOrDefault(c => c.Type == "community_id")?.Value;

    private static async Task<AuthTokenResponseDto> RefreshAsync(HttpClient client, string refreshToken)
    {
        var response = await TestAccounts.RefreshRawAsync(client, refreshToken);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthTokenResponseDto>())!;
    }

    [Fact]
    public async Task Login_after_join_has_community_id_without_tool_lib()
    {
        using var client = fixture.CreateProjectionClient();
        var account = await TestAccounts.RegisterAsync(client);
        await HandleAsync(Factory, Joined(account.Id, 7, At(9)));

        var tokens = await TestAccounts.LoginAsync(client, account.Email, account.Password);

        Assert.Equal("7", CommunityClaim(tokens.AccessToken));
    }

    [Fact]
    public async Task Refresh_after_join_has_community_id()
    {
        using var client = fixture.CreateProjectionClient();
        var account = await TestAccounts.RegisterAsync(client);
        await HandleAsync(Factory, Joined(account.Id, 7, At(9)));
        var first = await TestAccounts.LoginAsync(client, account.Email, account.Password);

        var second = await RefreshAsync(client, first.RefreshToken);

        Assert.Equal("7", CommunityClaim(second.AccessToken));
    }

    [Fact]
    public async Task Token_after_leave_has_no_community_id()
    {
        using var client = fixture.CreateProjectionClient();
        var account = await TestAccounts.RegisterAsync(client);
        await HandleAsync(Factory, Joined(account.Id, 7, At(9)));
        var first = await TestAccounts.LoginAsync(client, account.Email, account.Password);
        Assert.Equal("7", CommunityClaim(first.AccessToken));
        await HandleAsync(Factory, Left(account.Id, 7, At(10)));

        var refreshed = await RefreshAsync(client, first.RefreshToken);
        var loggedIn = await TestAccounts.LoginAsync(client, account.Email, account.Password);

        Assert.Null(CommunityClaim(refreshed.AccessToken));
        Assert.Null(CommunityClaim(loggedIn.AccessToken));
    }

    [Fact]
    public async Task User_without_membership_has_no_community_id()
    {
        using var client = fixture.CreateProjectionClient();
        var account = await TestAccounts.RegisterAsync(client);

        var tokens = await TestAccounts.LoginAsync(client, account.Email, account.Password);

        Assert.Null(CommunityClaim(tokens.AccessToken));
    }

    [Fact]
    public async Task A_redelivered_leave_event_does_not_undo_a_later_re_join()
    {
        using var client = fixture.CreateProjectionClient();
        var account = await TestAccounts.RegisterAsync(client);
        var leave = Left(account.Id, 7, At(9));
        await HandleAsync(Factory, leave);
        await HandleAsync(Factory, Joined(account.Id, 7, At(11)));

        await HandleAsync(Factory, leave);
        var tokens = await TestAccounts.LoginAsync(client, account.Email, account.Password);

        Assert.Equal("7", CommunityClaim(tokens.AccessToken));
    }

    [Fact]
    public async Task An_older_join_that_arrives_after_a_newer_leave_is_ignored_at_login()
    {
        using var client = fixture.CreateProjectionClient();
        var account = await TestAccounts.RegisterAsync(client);
        await HandleAsync(Factory, Left(account.Id, 7, At(10)));
        await HandleAsync(Factory, Joined(account.Id, 7, At(9)));

        var tokens = await TestAccounts.LoginAsync(client, account.Email, account.Password);

        Assert.Null(CommunityClaim(tokens.AccessToken));
    }

    [Fact]
    public async Task The_most_recently_joined_active_community_is_used_at_login()
    {
        using var client = fixture.CreateProjectionClient();
        var account = await TestAccounts.RegisterAsync(client);
        await HandleAsync(Factory, Joined(account.Id, 3, At(9)));
        await HandleAsync(Factory, Joined(account.Id, 5, At(10)));

        var tokens = await TestAccounts.LoginAsync(client, account.Email, account.Password);

        Assert.Equal("5", CommunityClaim(tokens.AccessToken));
    }
}
