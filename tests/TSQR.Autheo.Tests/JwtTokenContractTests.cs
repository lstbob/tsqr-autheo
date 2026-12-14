using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Domain;
using TSQR.Autheo.WebApi.Controllers;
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
            AllowSymmetricKey = true,
            Issuer = "tsqr-autheo",
            Audience = "tsqr-services",
            UserAudience = "tsqr-services",
            ExchangeSourceAudiences = "tsqr-services",
            AccessTokenExpirationMinutes = 15,
        }));
        var user = User.Create(
            new UserId(Guid.NewGuid()),
            "user@example.com",
            "password-hash",
            "Test User",
            RoleName.Regular).Value;

        var (accessToken, _, _) = service.IssueAccessToken(user, 42, TestGrants.Legacy(user), "127.0.0.1");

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
            AllowSymmetricKey = true,
            Issuer = "tsqr-autheo",
            Audience = "tsqr-services",
            UserAudience = "tsqr-services",
            ExchangeSourceAudiences = "tsqr-services",
            AccessTokenExpirationMinutes = 15,
        }));
        var user = User.Create(
            new UserId(Guid.NewGuid()),
            "user@example.com",
            "password-hash",
            "Test User",
            RoleName.Regular).Value;

        var (accessToken, _, _) = service.IssueAccessToken(user, null, TestGrants.Legacy(user), "127.0.0.1");

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(accessToken);
        Assert.DoesNotContain(jwt.Claims, c => c.Type == "community_id");
    }

    [Fact]
    public void IssueAccessToken_WithRsaPrivateKey_UsesRs256AndKid()
    {
        using var rsa = RSA.Create(2048);
        var service = CreateRsaService(rsa, keyId: "test-kid");
        var user = CreateUser();

        var (accessToken, _, _) = service.IssueAccessToken(user, 42, TestGrants.Legacy(user), "127.0.0.1");

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(accessToken);
        Assert.Equal(SecurityAlgorithms.RsaSha256, jwt.Header.Alg);
        Assert.Equal("test-kid", jwt.Header.Kid);
        Assert.NotNull(service.ValidateAccessToken(accessToken));
    }

    [Fact]
    public void ValidateAccessToken_WithDifferentRsaKey_ReturnsNull()
    {
        using var signingRsa = RSA.Create(2048);
        using var otherRsa = RSA.Create(2048);
        var signer = CreateRsaService(signingRsa, keyId: "test-kid");
        var other = CreateRsaService(otherRsa, keyId: "test-kid");
        var user = CreateUser();

        var (accessToken, _, _) = signer.IssueAccessToken(user, 42, TestGrants.Legacy(user), "127.0.0.1");

        Assert.Null(other.ValidateAccessToken(accessToken));
    }

    [Fact]
    public void IssueAccessToken_UsesGatewayAudienceAndUserTokenUse()
    {
        using var rsa = RSA.Create(2048);
        var service = new JwtTokenService(Options.Create(CreateExchangeOptions(rsa)));

        var (accessToken, _, _) = service.IssueAccessToken(CreateUser(), 42, TestGrants.Legacy(CreateUser()), "127.0.0.1");

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(accessToken);
        Assert.Contains("tsqr-gateway", jwt.Audiences);
        Assert.Contains(
            jwt.Claims,
            c => c.Type == JwtOptions.TokenUseClaim && c.Value == JwtOptions.UserTokenUse);
    }

    [Fact]
    public void IssueServiceToken_PreservesClaimsAndChangesAudience()
    {
        using var rsa = RSA.Create(2048);
        var service = new JwtTokenService(Options.Create(CreateExchangeOptions(rsa)));
        var user = CreateUser();
        var (userToken, _, _) = service.IssueAccessToken(user, 42, TestGrants.Legacy(user), "127.0.0.1");

        var (serviceToken, expiresAt) = service.IssueServiceToken(
            userToken,
            "tsqr-tool-lib");

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(serviceToken);
        Assert.Contains("tsqr-tool-lib", jwt.Audiences);
        Assert.Equal(
            user.Id.Value.ToString(),
            jwt.Claims.Single(c => c.Type == JwtRegisteredClaimNames.Sub).Value);
        Assert.Contains(
            jwt.Claims,
            c => c.Type == "community_id" && c.Value == "42");
        Assert.Contains(
            jwt.Claims,
            c => c.Type == JwtOptions.TokenUseClaim && c.Value == JwtOptions.ServiceTokenUse);
        Assert.True(expiresAt > DateTime.UtcNow);
        Assert.True(expiresAt <= DateTime.UtcNow.AddMinutes(5));
        Assert.NotNull(service.ValidateAccessToken(serviceToken, "tsqr-tool-lib"));
        Assert.Null(service.ValidateAccessToken(serviceToken, "tsqr-support"));
    }

    [Fact]
    public void IssueServiceToken_RejectsAudienceOutsideAllowList()
    {
        using var rsa = RSA.Create(2048);
        var service = new JwtTokenService(Options.Create(CreateExchangeOptions(rsa)));
        var (userToken, _, _) = service.IssueAccessToken(CreateUser(), 42, TestGrants.Legacy(CreateUser()), "127.0.0.1");

        var exception = Assert.Throws<InvalidOperationException>(
            () => service.IssueServiceToken(userToken, "tsqr-not-a-service"));

        Assert.Contains("not in the allowed service audience", exception.Message);
    }

    [Fact]
    public void IssueServiceToken_RejectsSourceAudienceThatIsNotExchangeable()
    {
        using var rsa = RSA.Create(2048);
        var service = new JwtTokenService(Options.Create(CreateExchangeOptions(rsa)));
        var toolLibToken = CreateSignedToken(rsa, "test-kid", "tsqr-tool-lib");

        Assert.Throws<UnauthorizedAccessException>(
            () => service.IssueServiceToken(toolLibToken, "tsqr-autheo"));
    }

    [Fact]
    public void IssueServiceToken_RejectsExpiredSourceToken()
    {
        using var rsa = RSA.Create(2048);
        var service = new JwtTokenService(Options.Create(CreateExchangeOptions(rsa)));
        var expiredToken = CreateSignedToken(
            rsa,
            "test-kid",
            "tsqr-gateway",
            DateTime.UtcNow.AddSeconds(-30));

        Assert.Throws<UnauthorizedAccessException>(
            () => service.IssueServiceToken(expiredToken, "tsqr-tool-lib"));
    }

    [Fact]
    public void IssueServiceToken_AllowsIdentityToExchangeForAutheo()
    {
        using var rsa = RSA.Create(2048);
        var service = new JwtTokenService(Options.Create(CreateExchangeOptions(rsa)));
        var user = CreateUser();
        var (userToken, _, _) = service.IssueAccessToken(user, 42, TestGrants.Legacy(user), "127.0.0.1");

        var (identityToken, _) = service.IssueServiceToken(userToken, "tsqr-identity");
        var (autheoToken, _) = service.IssueServiceToken(identityToken, "tsqr-autheo");

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(autheoToken);
        Assert.Contains("tsqr-autheo", jwt.Audiences);
        Assert.Equal(
            user.Id.Value.ToString(),
            jwt.Claims.Single(c => c.Type == JwtRegisteredClaimNames.Sub).Value);
        Assert.Contains(
            jwt.Claims,
            c => c.Type == JwtOptions.TokenUseClaim && c.Value == JwtOptions.ServiceTokenUse);
    }

    [Fact]
    public void JwtOptionsValidator_RejectsServiceAudienceEqualToUserAudience()
    {
        using var rsa = RSA.Create(2048);
        var options = CreateExchangeOptions(rsa);
        options.ServiceAudiences = "tsqr-gateway";

        var result = new JwtOptionsValidator().Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains("user audience", result.FailureMessage);
    }

    [Fact]
    public void JwtOptionsValidator_AcceptsRsaPrivateKey()
    {
        using var rsa = RSA.Create(2048);
        var validator = new JwtOptionsValidator();

        var result = validator.Validate(null, CreateRsaOptions(rsa, "test-kid"));

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void JwtOptionsValidator_RejectsShortRsaKey()
    {
        using var rsa = RSA.Create(1024);
        var validator = new JwtOptionsValidator();

        var result = validator.Validate(null, CreateRsaOptions(rsa, "test-kid"));

        Assert.True(result.Failed);
        Assert.Contains("2048", result.FailureMessage);
    }

    [Fact]
    public void JwtOptionsValidator_RejectsMalformedPrivateKey()
    {
        var validator = new JwtOptionsValidator();
        var options = new JwtOptions
        {
            PrivateKey = "not-a-pem-key",
            Issuer = "tsqr-autheo",
            Audience = "tsqr-services",
        };

        var result = validator.Validate(null, options);

        Assert.True(result.Failed);
    }

    [Fact]
    public void JwtOptionsValidator_RejectsMismatchedPublicKey()
    {
        using var privateRsa = RSA.Create(2048);
        using var otherRsa = RSA.Create(2048);
        var validator = new JwtOptionsValidator();
        var options = CreateRsaOptions(privateRsa, "test-kid");
        options.PublicKey = otherRsa.ExportSubjectPublicKeyInfoPem();

        var result = validator.Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains("does not match", result.FailureMessage);
    }

    [Fact]
    public void IssueAccessToken_WithKeyRing_UsesActiveKid()
    {
        using var oldRsa = RSA.Create(2048);
        using var newRsa = RSA.Create(2048);
        var service = CreateKeyRingService(
            newRsa,
            "v2",
            ("v1", oldRsa),
            ("v2", newRsa));

        var (accessToken, _, _) = service.IssueAccessToken(CreateUser(), 42, TestGrants.Legacy(CreateUser()), "127.0.0.1");

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(accessToken);
        Assert.Equal(SecurityAlgorithms.RsaSha256, jwt.Header.Alg);
        Assert.Equal("v2", jwt.Header.Kid);
    }

    [Fact]
    public void ValidateAccessToken_AcceptsTokenSignedByPreviousKeyDuringRotation()
    {
        using var oldRsa = RSA.Create(2048);
        using var newRsa = RSA.Create(2048);
        var service = CreateKeyRingService(
            newRsa,
            "v2",
            ("v1", oldRsa),
            ("v2", newRsa));
        var oldToken = CreateSignedToken(oldRsa, "v1");

        Assert.NotNull(service.ValidateAccessToken(oldToken));
    }

    [Fact]
    public void ValidateAccessToken_RejectsUnknownKidDuringRotation()
    {
        using var oldRsa = RSA.Create(2048);
        using var newRsa = RSA.Create(2048);
        using var unknownRsa = RSA.Create(2048);
        var service = CreateKeyRingService(
            newRsa,
            "v2",
            ("v1", oldRsa),
            ("v2", newRsa));
        var unknownToken = CreateSignedToken(unknownRsa, "v3");

        Assert.Null(service.ValidateAccessToken(unknownToken));
    }

    [Fact]
    public void ValidateAccessToken_RejectsTokenWithoutKidWhenKeyRingConfigured()
    {
        using var oldRsa = RSA.Create(2048);
        using var newRsa = RSA.Create(2048);
        var service = CreateKeyRingService(
            newRsa,
            "v2",
            ("v1", oldRsa),
            ("v2", newRsa));
        var tokenWithoutKid = CreateSignedToken(newRsa, keyId: null);

        Assert.Null(service.ValidateAccessToken(tokenWithoutKid));
    }

    [Fact]
    public void JwksService_PublishesEveryKeyInTheRing()
    {
        using var oldRsa = RSA.Create(2048);
        using var newRsa = RSA.Create(2048);
        var service = new JwksService(Options.Create(CreateKeyRingOptions(
            newRsa,
            "v2",
            ("v1", oldRsa),
            ("v2", newRsa))));

        var keys = service.GetKeys();

        Assert.Equal(["v1", "v2"], keys.Select(key => key.Kid).ToArray());
        Assert.All(keys, key =>
        {
            Assert.Equal("RSA", key.Kty);
            Assert.Equal("sig", key.Use);
            Assert.Equal(SecurityAlgorithms.RsaSha256, key.Alg);
            Assert.False(string.IsNullOrWhiteSpace(key.N));
            Assert.False(string.IsNullOrWhiteSpace(key.E));
        });
    }

    [Fact]
    public void JwksDocument_UsesStandardJwkPropertyNames()
    {
        using var oldRsa = RSA.Create(2048);
        using var newRsa = RSA.Create(2048);
        var jwks = new JwksService(Options.Create(CreateKeyRingOptions(
            newRsa,
            "v2",
            ("v1", oldRsa),
            ("v2", newRsa))));

        var json = JsonSerializer.Serialize(
            new JwksDocument(jwks.GetKeys()),
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        using var document = JsonDocument.Parse(json);

        Assert.True(document.RootElement.TryGetProperty("keys", out var keys));
        Assert.Equal(2, keys.GetArrayLength());
        foreach (var name in new[] { "kty", "use", "kid", "alg", "n", "e" })
            Assert.True(keys[0].TryGetProperty(name, out _), $"missing JWK property '{name}'");
    }

    [Fact]
    public void JwtOptionsValidator_AcceptsKeyRing()
    {
        using var oldRsa = RSA.Create(2048);
        using var newRsa = RSA.Create(2048);
        var validator = new JwtOptionsValidator();

        var result = validator.Validate(
            null,
            CreateKeyRingOptions(newRsa, "v2", ("v1", oldRsa), ("v2", newRsa)));

        Assert.True(result.Succeeded, result.FailureMessage);
    }

    [Fact]
    public void JwtOptionsValidator_RejectsActiveKeyMissingFromKeyRing()
    {
        using var oldRsa = RSA.Create(2048);
        using var activeRsa = RSA.Create(2048);
        var options = CreateRsaOptions(activeRsa, "v2");
        options.PublicKeys = BuildKeyRing(("v1", oldRsa));

        var result = new JwtOptionsValidator().Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains("v2", result.FailureMessage);
        Assert.Contains("PublicKeys", result.FailureMessage);
    }

    [Fact]
    public void JwtOptionsValidator_RejectsSinglePublicKeyThatDoesNotMatchActiveRingKey()
    {
        using var oldRsa = RSA.Create(2048);
        using var activeRsa = RSA.Create(2048);
        var options = CreateKeyRingOptions(
            activeRsa,
            "v2",
            ("v1", oldRsa),
            ("v2", activeRsa));
        options.PublicKeyBase64 = EncodePublicKey(oldRsa);

        var result = new JwtOptionsValidator().Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains("does not match the active key", result.FailureMessage);
    }

    [Fact]
    public void JwtOptionsValidator_RejectsMalformedKeyRingEntry()
    {
        using var activeRsa = RSA.Create(2048);
        var options = CreateRsaOptions(activeRsa, "v2");
        options.PublicKeys = "missing-separator";

        var result = new JwtOptionsValidator().Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains("kid=base64Pem", result.FailureMessage);
    }

    private static JwtTokenService CreateKeyRingService(
        RSA activeRsa,
        string activeKeyId,
        params (string Kid, RSA Rsa)[] keys) =>
        new(Options.Create(CreateKeyRingOptions(activeRsa, activeKeyId, keys)));

    private static JwtOptions CreateKeyRingOptions(
        RSA activeRsa,
        string activeKeyId,
        params (string Kid, RSA Rsa)[] keys)
    {
        var options = CreateRsaOptions(activeRsa, activeKeyId);
        options.PublicKeys = BuildKeyRing(keys);
        options.PublicKeyBase64 = EncodePublicKey(
            keys.Single(key => key.Kid == activeKeyId).Rsa);
        return options;
    }

    private static string BuildKeyRing(params (string Kid, RSA Rsa)[] keys) =>
        string.Join(
            ';',
            keys.Select(key => $"{key.Kid}={EncodePublicKey(key.Rsa)}"));

    private static string EncodePublicKey(RSA rsa) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(rsa.ExportSubjectPublicKeyInfoPem()));

    private static string CreateSignedToken(
        RSA rsa,
        string? keyId,
        string audience = "tsqr-services",
        DateTime? expires = null)
    {
        var signingKey = new RsaSecurityKey(rsa);
        if (keyId is not null)
            signingKey.KeyId = keyId;

        var token = new JwtSecurityToken(
            issuer: "tsqr-autheo",
            audience: audience,
            claims: [new Claim(JwtRegisteredClaimNames.Sub, Guid.NewGuid().ToString())],
            notBefore: DateTime.UtcNow.AddMinutes(-1),
            expires: expires ?? DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(signingKey, SecurityAlgorithms.RsaSha256));

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static JwtTokenService CreateRsaService(RSA rsa, string keyId) =>
        new(Options.Create(CreateRsaOptions(rsa, keyId)));

    private static JwtOptions CreateRsaOptions(RSA rsa, string keyId) => new()
    {
        PrivateKey = rsa.ExportPkcs8PrivateKeyPem(),
        KeyId = keyId,
        Issuer = "tsqr-autheo",
        Audience = "tsqr-services",
        UserAudience = "tsqr-services",
        ExchangeSourceAudiences = "tsqr-services",
        AccessTokenExpirationMinutes = 15,
    };

    private static JwtOptions CreateExchangeOptions(RSA rsa)
    {
        var options = CreateRsaOptions(rsa, "test-kid");
        options.Audience = "tsqr-autheo";
        options.UserAudience = "tsqr-gateway";
        options.ServiceAudiences =
            "tsqr-autheo;tsqr-tool-lib;tsqr-support;tsqr-identity";
        options.ExchangeSourceAudiences = "tsqr-gateway;tsqr-identity";
        options.ServiceTokenExpirationMinutes = 5;
        return options;
    }

    private static User CreateUser() =>
        User.Create(
            new UserId(Guid.NewGuid()),
            "user@example.com",
            "password-hash",
            "Test User",
            RoleName.Regular).Value;
}
