using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.IdentityModel.Tokens;

namespace TSQR.Autheo.IntegrationTests;

public sealed class TestTokenFactory(TestSigningKey key)
{
    public const string Issuer = "tsqr-autheo";
    public const string AutheoAudience = "tsqr-autheo";
    public const string GatewayAudience = "tsqr-gateway";

    public string CreateUserToken(
        Guid sub,
        string role = "Regular",
        int? communityId = null,
        string audience = AutheoAudience) =>
        Create(key, sub, role, communityId, audience);

    public static string CreateWithDifferentKey(Guid sub, string role = "Regular")
    {
        var other = new TestSigningKey(TestSigningKey.DefaultKeyId);
        return Create(other, sub, role, null, AutheoAudience);
    }

    private static string Create(TestSigningKey signingKey, Guid sub, string role, int? communityId, string audience)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, sub.ToString()),
            new("role", role),
            new("token_use", "user"),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
        };
        if (communityId is not null)
            claims.Add(new Claim("community_id", communityId.Value.ToString()));

        var token = new JwtSecurityToken(
            issuer: Issuer,
            audience: audience,
            claims: claims,
            notBefore: DateTime.UtcNow.AddMinutes(-1),
            expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(signingKey.RsaSecurityKey, SecurityAlgorithms.RsaSha256));

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
