using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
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

    [Fact]
    public void IssueAccessToken_WithRsaPrivateKey_UsesRs256AndKid()
    {
        using var rsa = RSA.Create(2048);
        var service = CreateRsaService(rsa, keyId: "test-kid");
        var user = CreateUser();

        var (accessToken, _, _) = service.IssueAccessToken(user, 42, "127.0.0.1");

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

        var (accessToken, _, _) = signer.IssueAccessToken(user, 42, "127.0.0.1");

        Assert.Null(other.ValidateAccessToken(accessToken));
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

    private static JwtTokenService CreateRsaService(RSA rsa, string keyId) =>
        new(Options.Create(CreateRsaOptions(rsa, keyId)));

    private static JwtOptions CreateRsaOptions(RSA rsa, string keyId) => new()
    {
        PrivateKey = rsa.ExportPkcs8PrivateKeyPem(),
        KeyId = keyId,
        Issuer = "tsqr-autheo",
        Audience = "tsqr-services",
        AccessTokenExpirationMinutes = 15,
    };

    private static User CreateUser() =>
        User.Create(
            new UserId(Guid.NewGuid()),
            "user@example.com",
            "password-hash",
            "Test User",
            RoleName.Regular).Value;
}
