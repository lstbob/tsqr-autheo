using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using TSQR.Autheo.Domain;
using TSQR.Common.Authorization;

namespace TSQR.Autheo.Application.Services;

public sealed class JwtOptions
{
    public const string DefaultKeyId = "tsqr-autheo-v1";

    /// <summary>Legacy symmetric signing key. Used only when no RSA private key is configured.</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>PEM-encoded RSA private key. Prefer <see cref="PrivateKeyPath"/> or <see cref="PrivateKeyBase64"/> in deployment.</summary>
    public string PrivateKey { get; set; } = string.Empty;

    /// <summary>Base64-encoded PEM RSA private key.</summary>
    public string PrivateKeyBase64 { get; set; } = string.Empty;

    /// <summary>Path to a PEM RSA private key file.</summary>
    public string PrivateKeyPath { get; set; } = string.Empty;

    /// <summary>PEM-encoded RSA public key. Optional; derived from the private key when omitted.</summary>
    public string PublicKey { get; set; } = string.Empty;

    /// <summary>Base64-encoded PEM RSA public key.</summary>
    public string PublicKeyBase64 { get; set; } = string.Empty;

    /// <summary>Path to a PEM RSA public key file.</summary>
    public string PublicKeyPath { get; set; } = string.Empty;

    /// <summary>
    /// Optional key ring of semicolon-separated <c>kid=base64Pem</c> entries.
    /// The active <see cref="KeyId"/> must be present. During rotation this
    /// includes both the outgoing and incoming public keys.
    /// </summary>
    public string PublicKeys { get; set; } = string.Empty;

    public string KeyId { get; set; } = DefaultKeyId;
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

public sealed class JwtTokenService : IJwtTokenService, IDisposable
{
    private readonly JwtOptions _opts;
    private readonly JwtSigningMaterial _material;

    public JwtTokenService(IOptions<JwtOptions> options)
    {
        _opts = options.Value;
        _material = JwtKeyMaterial.Create(_opts);
    }

    public (string accessToken, DateTime expiresAt, string refreshToken) IssueAccessToken(
        User user,
        int? communityId,
        string? createdByIp)
    {
        var expiresAt = DateTime.UtcNow.AddMinutes(_opts.AccessTokenExpirationMinutes);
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
            signingCredentials: _material.SigningCredentials);
        var accessToken = new JwtSecurityTokenHandler().WriteToken(token);
        var refreshToken = GenerateRefreshToken();
        return (accessToken, expiresAt, refreshToken);
    }

    public ClaimsPrincipal? ValidateAccessToken(string accessToken)
    {
        if (string.IsNullOrWhiteSpace(accessToken))
            return null;
        var handler = new JwtSecurityTokenHandler();
        try
        {
            var principal = handler.ValidateToken(
                accessToken,
                _material.ValidationParameters,
                out _);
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

    public void Dispose()
    {
        _material.Dispose();
    }
}
