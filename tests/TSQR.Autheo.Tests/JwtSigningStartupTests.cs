using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace TSQR.Autheo.Tests;

public class JwtSigningStartupTests
{
    private const string SymmetricKey = "startup-test-symmetric-key-0123456789abc";
    private const string RsaRequiredMessage = "requires an RSA private key outside Development";
    private static readonly string VerifierPublicKeyPem = CreatePublicKeyPem();

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    [InlineData("Testing")]
    public void Host_DoesNotStart_WithoutRsaPrivateKey_OutsideDevelopment(string environment)
    {
        using var factory = CreateFactory(environment);

        var exception = Record.Exception(() => factory.CreateClient());

        Assert.NotNull(exception);
        Assert.Contains(RsaRequiredMessage, exception.ToString());
    }

    [Fact]
    public void Host_DoesNotStart_InProduction_WhenConfigurationAllowsSymmetricKey()
    {
        using var factory = CreateFactory("Production", ("Jwt:AllowSymmetricKey", "true"));

        var exception = Record.Exception(() => factory.CreateClient());

        Assert.NotNull(exception);
        Assert.Contains(RsaRequiredMessage, exception.ToString());
    }

    [Fact]
    public void Host_Starts_InDevelopment_WithSymmetricKeyOnly()
    {
        using var factory = CreateFactory("Development");

        using var client = factory.CreateClient();

        Assert.NotNull(client);
    }

    private static WebApplicationFactory<Program> CreateFactory(
        string environment,
        params (string Key, string Value)[] settings) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environment);
            builder.UseSetting("ConnectionStrings:DefaultConnection", "Host=localhost;Database=autheo_startup_test");
            builder.UseSetting("Jwt:Key", SymmetricKey);
            builder.UseSetting("Jwt:PrivateKey", "");
            builder.UseSetting("Jwt:PrivateKeyBase64", "");
            builder.UseSetting("Jwt:PrivateKeyPath", "");
            builder.UseSetting("Jwt:PublicKey", VerifierPublicKeyPem);
            builder.UseSetting("Jwt:PublicKeyBase64", "");
            builder.UseSetting("Jwt:PublicKeyPath", "");
            builder.UseSetting("Jwt:PublicKeys", "");
            foreach (var (key, value) in settings)
                builder.UseSetting(key, value);
        });

    private static string CreatePublicKeyPem()
    {
        using var rsa = RSA.Create(2048);
        return rsa.ExportSubjectPublicKeyInfoPem();
    }
}
