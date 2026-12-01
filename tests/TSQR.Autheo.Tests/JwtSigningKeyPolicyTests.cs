using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using TSQR.Autheo.Application.Services;

namespace TSQR.Autheo.Tests;

public class JwtSigningKeyPolicyTests
{
    private const string SymmetricKey = "test-key-at-least-32-characters-long!!!!";
    private const string RsaRequiredMessage = "requires an RSA private key outside Development";

    [Fact]
    public void JwtOptions_AllowSymmetricKey_DefaultsToFalse()
    {
        Assert.False(new JwtOptions().AllowSymmetricKey);
    }

    [Fact]
    public void JwtOptionsValidator_RejectsSymmetricKey_WhenSymmetricKeyIsNotAllowed()
    {
        var options = BaseOptions();
        options.Key = SymmetricKey;
        options.AllowSymmetricKey = false;

        var result = new JwtOptionsValidator().Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains(RsaRequiredMessage, result.FailureMessage);
    }

    [Fact]
    public void JwtOptionsValidator_AcceptsSymmetricKey_WhenSymmetricKeyIsAllowed()
    {
        var options = BaseOptions();
        options.Key = SymmetricKey;
        options.AllowSymmetricKey = true;

        var result = new JwtOptionsValidator().Validate(null, options);

        Assert.True(result.Succeeded, result.FailureMessage);
    }

    [Fact]
    public void JwtOptionsValidator_AcceptsRsaPrivateKey_WhenSymmetricKeyIsNotAllowed()
    {
        using var rsa = RSA.Create(2048);
        var options = BaseOptions();
        options.PrivateKey = rsa.ExportPkcs8PrivateKeyPem();
        options.KeyId = "test-kid";
        options.AllowSymmetricKey = false;

        var result = new JwtOptionsValidator().Validate(null, options);

        Assert.True(result.Succeeded, result.FailureMessage);
    }

    [Fact]
    public void JwtTokenService_Throws_WhenOnlySymmetricKeyIsConfiguredAndNotAllowed()
    {
        var options = BaseOptions();
        options.Key = SymmetricKey;
        options.AllowSymmetricKey = false;

        var exception = Assert.Throws<InvalidOperationException>(
            () => new JwtTokenService(Options.Create(options)));

        Assert.Contains(RsaRequiredMessage, exception.Message);
    }

    private static JwtOptions BaseOptions() => new()
    {
        Issuer = "tsqr-autheo",
        Audience = "tsqr-services",
        UserAudience = "tsqr-services",
        ServiceAudiences = "tsqr-autheo",
        ExchangeSourceAudiences = "tsqr-services",
        AccessTokenExpirationMinutes = 15,
    };
}
