using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.RateLimiting;
using TSQR.Autheo.WebApi.Controllers;
using TSQR.Autheo.WebApi.RateLimiting;

namespace TSQR.Autheo.Tests;

public class RegistrationEndpointRemovalTests
{
    private static readonly string VerifierPublicKeyPem = CreatePublicKeyPem();

    [Fact]
    public async Task The_registration_endpoint_does_not_exist()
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

        using var response = await client.PostAsJsonAsync(
            "/api/auth/register", new { email = "ada@example.org", fullName = "Ada Lovelace" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public void The_authentication_controller_has_no_action_routed_to_POST_register()
    {
        var routed = typeof(AuthController)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .SelectMany(m => m.GetCustomAttributes<HttpMethodAttribute>(), (m, a) => (Method: m, Attribute: a))
            .Where(x => x.Attribute.HttpMethods.Contains("POST", StringComparer.OrdinalIgnoreCase)
                        && string.Equals(x.Attribute.Template, "register", StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.Empty(routed);
        Assert.Null(typeof(AuthController).GetMethod("Register"));
    }

    [Fact]
    public void Only_the_login_and_forgot_password_policies_exist()
    {
        var options = new RateLimiterOptions();

        AuthRateLimitPolicies.Configure(options, new RateLimitingOptions());

        var map = typeof(RateLimiterOptions)
            .GetProperty("PolicyMap", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance)!
            .GetValue(options)!;
        var names = ((System.Collections.IDictionary)map).Keys.Cast<string>().OrderBy(k => k).ToList();
        Assert.Equal(["auth-forgot-password", "auth-login"], names);

        var constants = typeof(AuthRateLimitPolicies)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!)
            .OrderBy(v => v)
            .ToList();
        Assert.Equal(["auth-forgot-password", "auth-login"], constants);
        Assert.Null(typeof(RateLimitingOptions).GetProperty("Register"));
    }

    private static string CreatePublicKeyPem()
    {
        using var rsa = RSA.Create(2048);
        return rsa.ExportSubjectPublicKeyInfoPem();
    }
}
