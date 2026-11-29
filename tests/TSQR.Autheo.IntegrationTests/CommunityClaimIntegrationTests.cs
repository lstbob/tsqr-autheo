using System.IdentityModel.Tokens.Jwt;

namespace TSQR.Autheo.IntegrationTests;

[Collection(AutheoCollection.Name)]
public sealed class CommunityClaimIntegrationTests(AutheoFixture fixture)
{
    [Fact]
    public async Task Login_without_a_community_gives_a_token_without_community_id()
    {
        using var client = fixture.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);
        fixture.Factory.CommunityResolver.CommunityId = null;

        var tokens = await TestAccounts.LoginAsync(client, account.Email, account.Password);

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(tokens.AccessToken);
        Assert.DoesNotContain(jwt.Claims, c => c.Type == "community_id");
    }

    [Fact]
    public async Task Login_with_a_community_gives_a_token_with_community_id()
    {
        using var client = fixture.CreateClient();
        var account = await TestAccounts.RegisterAsync(client);
        fixture.Factory.CommunityResolver.CommunityId = 7;
        try
        {
            var tokens = await TestAccounts.LoginAsync(client, account.Email, account.Password);

            var jwt = new JwtSecurityTokenHandler().ReadJwtToken(tokens.AccessToken);
            Assert.Equal("7", jwt.Claims.Single(c => c.Type == "community_id").Value);
        }
        finally
        {
            fixture.Factory.CommunityResolver.CommunityId = null;
        }
    }
}
