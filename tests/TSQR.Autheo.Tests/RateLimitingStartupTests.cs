using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace TSQR.Autheo.Tests;

public class RateLimitingStartupTests
{
    private static readonly string VerifierPublicKeyPem = CreatePublicKeyPem();

    [Theory]
    [InlineData("RateLimiting:Login:PermitLimit", "0")]
    [InlineData("RateLimiting:Login:WindowSeconds", "0")]
    [InlineData("RateLimiting:ForgotPassword:PermitLimit", "0")]
    [InlineData("RateLimiting:ForgotPassword:WindowSeconds", "0")]
    [InlineData("RateLimiting:Register:PermitLimit", "0")]
    [InlineData("RateLimiting:Register:WindowSeconds", "-1")]
    public void Host_DoesNotStart_WhenRateLimitValueIsNotPositive(string key, string value)
    {
        using var factory = CreateFactory((key, value));

        var exception = Record.Exception(() => factory.CreateClient());

        Assert.NotNull(exception);
        Assert.Contains(key, exception.ToString());
    }

    [Fact]
    public void Host_Starts_WithDefaultRateLimits()
    {
        using var factory = CreateFactory();

        using var client = factory.CreateClient();

        Assert.NotNull(client);
    }

    [Fact]
    public void Host_Starts_WithCustomPositiveRateLimits()
    {
        using var factory = CreateFactory(
            ("RateLimiting:Login:PermitLimit", "50"),
            ("RateLimiting:Login:WindowSeconds", "30"),
            ("RateLimiting:ForgotPassword:PermitLimit", "20"),
            ("RateLimiting:ForgotPassword:WindowSeconds", "10"),
            ("RateLimiting:Register:PermitLimit", "100"),
            ("RateLimiting:Register:WindowSeconds", "600"));

        using var client = factory.CreateClient();

        Assert.NotNull(client);
    }

    private static WebApplicationFactory<Program> CreateFactory(
        params (string Key, string Value)[] settings) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:DefaultConnection", "Host=localhost;Database=autheo_startup_test");
            builder.UseSetting("Jwt:Key", "startup-test-symmetric-key-0123456789abc");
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
