using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using TSQR.Autheo.Domain;
using TSQR.Common.Authorization;

namespace TSQR.Autheo.Application.Services;

public sealed class JwtOptions
{
    public string Key { get; set; } = string.Empty;
    public string Issuer { get; set; } = "tsqr-autheo";
    public string Audience { get; set; } = "tsqr-services";
    public int AccessTokenExpirationMinutes { get; set; } = 15;
    public int RefreshTokenExpirationDays { get; set; } = 7;
}

public interface IJwtTokenService
{
    (string accessToken, DateTime expiresAt, string refreshToken) IssueAccessToken(
        User user,
        int? communityId,
        string? createdByIp);

    ClaimsPrincipal? ValidateAccessToken(string accessToken);
}

public sealed class JwtTokenService(IOptions<JwtOptions> options) : IJwtTokenService
{
    private readonly JwtOptions _opts = options.Value;

    public (string accessToken, DateTime expiresAt, string refreshToken) IssueAccessToken(
        User user,
        int? communityId,
        string? createdByIp)
    {
        if (string.IsNullOrWhiteSpace(_opts.Key) || _opts.Key.Length < 32)
            throw new InvalidOperationException("JWT signing key must be configured and at least 32 characters.");

        var expiresAt = DateTime.UtcNow.AddMinutes(_opts.AccessTokenExpirationMinutes);
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_opts.Key));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var role = user.Role.ToClaimValue();
        var claims = new List<Claim>
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.Value.ToString()),
            new Claim(JwtRegisteredClaimNames.Email, user.Email),
            new Claim(JwtRegisteredClaimNames.Name, user.FullName),
            new Claim(ClaimTypes.Role, role),
            new Claim("role", role),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
        };
        if (communityId is > 0)
        {
            claims.Add(new Claim(
                "community_id",
                communityId.Value.ToString(CultureInfo.InvariantCulture)));
        }
        claims.AddRange(RolePermissions.ForRole(role)
            .Select(permission => new Claim("permission", permission)));
        var token = new JwtSecurityToken(
            issuer: _opts.Issuer,
            audience: _opts.Audience,
            claims: claims,
            expires: expiresAt,
            signingCredentials: creds);
        var accessToken = new JwtSecurityTokenHandler().WriteToken(token);
        var refreshToken = GenerateRefreshToken();
        return (accessToken, expiresAt, refreshToken);
    }

    public ClaimsPrincipal? ValidateAccessToken(string accessToken)
    {
        if (string.IsNullOrWhiteSpace(accessToken))
            return null;
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_opts.Key));
        var handler = new JwtSecurityTokenHandler();
        try
        {
            var principal = handler.ValidateToken(accessToken, new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                ValidIssuer = _opts.Issuer,
                ValidAudience = _opts.Audience,
                IssuerSigningKey = key,
                ClockSkew = TimeSpan.Zero,
            }, out _);
            return principal;
        }
        catch
        {
            return null;
        }
    }

    public string GenerateRefreshToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes);
    }

    public static string HashRefreshToken(string token)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }
}