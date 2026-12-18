using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Infrastructure.Dapper;

namespace TSQR.Autheo.Tests;

public class LoginAttemptTrackerRegistrationTests
{
    private static readonly string VerifierPublicKeyPem = CreatePublicKeyPem();

    [Fact]
    public void The_WebApi_resolves_the_database_tracker()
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
        });
        using var client = factory.CreateClient();

        var tracker = factory.Services.GetRequiredService<ILoginAttemptTracker>();

        Assert.IsType<DapperLoginAttemptTracker>(tracker);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void The_database_tracker_requires_a_connection_string(string connectionString)
    {
        Assert.Throws<ArgumentException>(() =>
            new DapperLoginAttemptTracker(connectionString, new AccountLockoutOptions(), TimeProvider.System));
    }

    private static string CreatePublicKeyPem()
    {
        using var rsa = RSA.Create(2048);
        return rsa.ExportSubjectPublicKeyInfoPem();
    }
}
