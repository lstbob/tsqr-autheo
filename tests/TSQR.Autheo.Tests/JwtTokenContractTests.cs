using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.Extensions.Options;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Domain;
using TSQR.Common.Authorization;

namespace TSQR.Autheo.Tests;

public class JwtTokenContractTests
{
    [Fact]
    public void IssueAccessToken_UsesSubAsCanonicalIdentityAndOmitsMbr()
    {
        var service = new JwtTokenService(Options.Create(new JwtOptions
        {
            Key = "test-key-at-least-32-characters-long!!",
            Issuer = "tsqr-autheo",
            Audience = "tsqr-services",
            AccessTokenExpirationMinutes = 15,
        }));
        var user = User.Create(
            new UserId(Guid.NewGuid()),
            "user@example.com",
            "password-hash",
            "Test User",
            RoleName.Regular).Value;

        var (accessToken, _, _) = service.IssueAccessToken(user, 42, "127.0.0.1");

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(accessToken);
        Assert.Equal(
            user.Id.Value.ToString(),
            jwt.Claims.Single(c => c.Type == JwtRegisteredClaimNames.Sub).Value);
        Assert.DoesNotContain(jwt.Claims, c => c.Type == "mbr");
        Assert.Contains(
            jwt.Claims,
            c => c.Type == "community_id" && c.Value == "42");
        Assert.Contains(
            jwt.Claims,
            c => c.Type == ClaimTypes.Role && c.Value == "Regular");
        Assert.Contains(
            jwt.Claims,
            c => c.Type == "role" && c.Value == "Regular");
        Assert.Contains(
            jwt.Claims,
            c => c.Type == "permission" && c.Value == Permissions.ReservationsSelfService);
        Assert.DoesNotContain(
            jwt.Claims,
            c => c.Type == "permission" && c.Value == Permissions.ToolsManage);
    }

    [Fact]
    public void IssueAccessToken_OmitsCommunityClaimWhenLookupFails()
    {
        var service = new JwtTokenService(Options.Create(new JwtOptions
        {
            Key = "test-key-at-least-32-characters-long!!",
            Issuer = "tsqr-autheo",
            Audience = "tsqr-services",
            AccessTokenExpirationMinutes = 15,
        }));
        var user = User.Create(
            new UserId(Guid.NewGuid()),
            "user@example.com",
            "password-hash",
            "Test User",
            RoleName.Regular).Value;

        var (accessToken, _, _) = service.IssueAccessToken(user, null, "127.0.0.1");

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(accessToken);
        Assert.DoesNotContain(jwt.Claims, c => c.Type == "community_id");
    }
}
