using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using TSQR.Autheo.Domain;

namespace TSQR.Autheo.Application.Services;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";
    public const string DefaultKeyId = "tsqr-autheo-v1";
    public const string DefaultUserAudience = "tsqr-gateway";
    public const string DefaultServiceAudiences =
        "tsqr-autheo;tsqr-tool-lib;tsqr-support;tsqr-identity;tsqr-soup-kitchen;tsqr-communities;tsqr-learning";
    public const string DefaultExchangeSourceAudiences = "tsqr-gateway;tsqr-identity";
    public const string TokenUseClaim = "token_use";
    public const string UserTokenUse = "user";
    public const string ServiceTokenUse = "service";
    public const int DefaultServiceTokenExpirationMinutes = 5;

    /// <summary>Legacy symmetric signing key. Used only in Development when no RSA private key is configured.</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>Allows the symmetric <see cref="Key"/> when no RSA private key is configured. The host sets it from the environment.</summary>
    public bool AllowSymmetricKey { get; set; }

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

    /// <summary>Audience of autheo's own API. Gateway exchanges user tokens for this audience.</summary>
    public string Audience { get; set; } = "tsqr-autheo";

    /// <summary>Audience of user access tokens. Only the gateway should validate this audience.</summary>
    public string UserAudience { get; set; } = DefaultUserAudience;

    /// <summary>
    /// Semicolon-separated audiences that the gateway may exchange tokens for.
    /// The gateway uses <c>tsqr-{clusterId}</c> for each downstream service.
    /// </summary>
    public string ServiceAudiences { get; set; } = DefaultServiceAudiences;

    /// <summary>
    /// Semicolon-separated audiences accepted by the internal token-exchange
    /// endpoint. Gateway user tokens and identity service tokens are allowed;
    /// other service tokens cannot be re-exchanged.
    /// </summary>
    public string ExchangeSourceAudiences { get; set; } = DefaultExchangeSourceAudiences;

    /// <summary>Lifetime of exchanged service tokens. Never exceeds the source token's remaining lifetime.</summary>
    public int ServiceTokenExpirationMinutes { get; set; } = DefaultServiceTokenExpirationMinutes;

    public int AccessTokenExpirationMinutes { get; set; } = 15;
    public int RefreshTokenExpirationDays { get; set; } = 7;

    public IReadOnlyList<string> GetServiceAudiences() => Split(ServiceAudiences);

    public IReadOnlyList<string> GetExchangeSourceAudiences() => Split(ExchangeSourceAudiences);

    public bool IsAllowedServiceAudience(string audience) =>
        !string.IsNullOrWhiteSpace(audience)
        && !string.Equals(audience, UserAudience, StringComparison.Ordinal)
        && GetServiceAudiences().Contains(audience, StringComparer.Ordinal);

    public bool IsAllowedExchangeSourceAudience(string audience) =>
        !string.IsNullOrWhiteSpace(audience)
        && GetExchangeSourceAudiences().Contains(audience, StringComparer.Ordinal);

    private static IReadOnlyList<string> Split(string value) =>
        value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
}

public interface IJwtTokenService
{
    (string accessToken, DateTime expiresAt, string refreshToken) IssueAccessToken(
        User user,
        int? communityId,
        AccessGrants grants,
        string? createdByIp);

    (string accessToken, DateTime expiresAt) IssueServiceToken(
        string sourceToken,
        string audience);

    ClaimsPrincipal? ValidateAccessToken(
        string accessToken,
        string? expectedAudience = null);

    ClaimsPrincipal? ValidateExchangeToken(string accessToken);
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
        AccessGrants grants,
        string? createdByIp)
    {
        var expiresAt = DateTime.UtcNow.AddMinutes(_opts.AccessTokenExpirationMinutes);
        var claims = new List<Claim>
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.Value.ToString()),
            new Claim(JwtRegisteredClaimNames.Email, user.Email),
            new Claim(JwtRegisteredClaimNames.Name, user.FullName),
            new Claim(ClaimTypes.Role, grants.Role),
            new Claim("role", grants.Role),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new Claim(JwtOptions.TokenUseClaim, JwtOptions.UserTokenUse),
        };
        if (communityId is > 0)
        {
            claims.Add(new Claim(
                "community_id",
                communityId.Value.ToString(CultureInfo.InvariantCulture)));
        }
        claims.AddRange(grants.Permissions
            .Select(permission => new Claim("permission", permission)));
        var token = new JwtSecurityToken(
            issuer: _opts.Issuer,
            audience: _opts.UserAudience,
            claims: claims,
            expires: expiresAt,
            signingCredentials: _material.SigningCredentials);
        var accessToken = new JwtSecurityTokenHandler().WriteToken(token);
        var refreshToken = GenerateRefreshToken();
        return (accessToken, expiresAt, refreshToken);
    }

    public (string accessToken, DateTime expiresAt) IssueServiceToken(
        string sourceToken,
        string audience)
    {
        if (!_opts.IsAllowedServiceAudience(audience))
            throw new InvalidOperationException(
                $"Audience '{audience}' is not in the allowed service audience list.");

        var principal = ValidateExchangeToken(sourceToken);
        if (principal is null)
            throw new UnauthorizedAccessException(
                "The token is not valid for service-token exchange.");

        var handler = new JwtSecurityTokenHandler();
        var sourceJwt = handler.ReadJwtToken(sourceToken);
        var sourceAudience = sourceJwt.Audiences.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(sourceAudience)
            || !_opts.IsAllowedExchangeSourceAudience(sourceAudience))
        {
            throw new UnauthorizedAccessException(
                "The token audience is not allowed for service-token exchange.");
        }

        if (string.Equals(sourceAudience, audience, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "The target audience must differ from the source token audience.");
        }

        var now = DateTime.UtcNow;
        var expiresAt = now.AddMinutes(_opts.ServiceTokenExpirationMinutes);
        if (sourceJwt.ValidTo < expiresAt)
            expiresAt = sourceJwt.ValidTo;
        if (expiresAt <= now)
            throw new UnauthorizedAccessException("The source token has expired.");

        var claims = sourceJwt.Claims
            .Where(claim => !ReservedClaims.Contains(claim.Type))
            .Select(claim => new Claim(
                claim.Type,
                claim.Value,
                claim.ValueType,
                claim.Issuer,
                claim.OriginalIssuer))
            .ToList();
        claims.Add(new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()));
        claims.Add(new Claim(JwtOptions.TokenUseClaim, JwtOptions.ServiceTokenUse));

        var serviceToken = new JwtSecurityToken(
            issuer: _opts.Issuer,
            audience: audience,
            claims: claims,
            notBefore: now,
            expires: expiresAt,
            signingCredentials: _material.SigningCredentials);

        return (handler.WriteToken(serviceToken), expiresAt);
    }

    public ClaimsPrincipal? ValidateAccessToken(
        string accessToken,
        string? expectedAudience = null)
    {
        if (string.IsNullOrWhiteSpace(accessToken))
            return null;

        var parameters = _material.ValidationParameters;
        var audience = expectedAudience ?? _opts.UserAudience;
        if (!string.IsNullOrWhiteSpace(audience)
            && !string.Equals(parameters.ValidAudience, audience, StringComparison.Ordinal))
        {
            parameters = parameters.Clone();
            parameters.ValidAudience = audience;
            parameters.ValidAudiences = null;
        }

        return ValidateToken(accessToken, parameters);
    }

    public ClaimsPrincipal? ValidateExchangeToken(string accessToken)
    {
        if (string.IsNullOrWhiteSpace(accessToken))
            return null;

        var sources = _opts.GetExchangeSourceAudiences();
        if (sources.Count == 0)
            return null;

        var parameters = _material.ValidationParameters.Clone();
        parameters.ValidAudience = null;
        parameters.ValidAudiences = sources;
        return ValidateToken(accessToken, parameters);
    }

    private static ClaimsPrincipal? ValidateToken(
        string accessToken,
        TokenValidationParameters parameters)
    {
        try
        {
            return new JwtSecurityTokenHandler().ValidateToken(
                accessToken,
                parameters,
                out _);
        }
        catch
        {
            return null;
        }
    }

    private static readonly HashSet<string> ReservedClaims = new(StringComparer.Ordinal)
    {
        JwtRegisteredClaimNames.Iss,
        JwtRegisteredClaimNames.Aud,
        JwtRegisteredClaimNames.Exp,
        JwtRegisteredClaimNames.Nbf,
        JwtRegisteredClaimNames.Iat,
        JwtRegisteredClaimNames.Jti,
        JwtOptions.TokenUseClaim,
    };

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
