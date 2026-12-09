using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace TSQR.Autheo.Tests;

public class RateLimitingPipelineTests
{
    private static readonly string VerifierPublicKeyPem = CreatePublicKeyPem();

    [Theory]
    [InlineData("login", "Login", 2)]
    [InlineData("forgot-password", "ForgotPassword", 3)]
    [InlineData("register", "Register", 1)]
    public async Task ConfiguredPermitLimit_IsAppliedByThePipeline(string route, string policy, int limit)
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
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
            builder.UseSetting($"RateLimiting:{policy}:PermitLimit", limit.ToString());
            builder.UseSetting($"RateLimiting:{policy}:WindowSeconds", "3600");
        });
        using var client = factory.CreateClient();

        for (var i = 0; i < limit; i++)
        {
            using var allowed = await client.PostAsJsonAsync($"/api/auth/{route}", new { });
            Assert.NotEqual(HttpStatusCode.TooManyRequests, allowed.StatusCode);
        }

        using var rejected = await client.PostAsJsonAsync($"/api/auth/{route}", new { });
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
    }

    private static string CreatePublicKeyPem()
    {
        using var rsa = RSA.Create(2048);
        return rsa.ExportSubjectPublicKeyInfoPem();
    }
}
