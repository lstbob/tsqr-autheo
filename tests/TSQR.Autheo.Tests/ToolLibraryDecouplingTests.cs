using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Infrastructure.Dapper.Repositories;

namespace TSQR.Autheo.Tests;

public class ToolLibraryDecouplingTests
{
    private static readonly string VerifierPublicKeyPem = CreatePublicKeyPem();

    [Fact]
    public void Application_assembly_has_no_tool_library_type()
    {
        var offending = typeof(ICommunityResolver).Assembly.GetTypes()
            .Where(t => t.FullName!.Contains("ToolLibrary", StringComparison.OrdinalIgnoreCase))
            .Select(t => t.FullName)
            .ToList();

        Assert.Empty(offending);
    }

    [Theory]
    [InlineData("appsettings.json")]
    [InlineData("appsettings.Development.json")]
    public void Appsettings_has_no_ToolLibrary_section(string fileName)
    {
        var path = Path.Combine(RepositoryRoot(), "src", "TSQR.Autheo.WebApi", fileName);
        using var document = JsonDocument.Parse(
            File.ReadAllText(path),
            new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });

        var names = document.RootElement.EnumerateObject().Select(p => p.Name).ToList();

        Assert.DoesNotContain(names, n => n.Equals("ToolLibrary", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Community_resolver_is_the_projection_store_without_http_client()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:DefaultConnection", "Host=localhost;Database=autheo_decoupling_test");
            builder.UseSetting("Jwt:Key", "startup-test-symmetric-key-0123456789abc");
            builder.UseSetting("Jwt:PrivateKey", "");
            builder.UseSetting("Jwt:PrivateKeyBase64", "");
            builder.UseSetting("Jwt:PrivateKeyPath", "");
            builder.UseSetting("Jwt:PublicKey", VerifierPublicKeyPem);
            builder.UseSetting("Jwt:PublicKeyBase64", "");
            builder.UseSetting("Jwt:PublicKeyPath", "");
            builder.UseSetting("Jwt:PublicKeys", "");
        });

        using var scope = factory.Services.CreateScope();
        var resolver = scope.ServiceProvider.GetRequiredService<ICommunityResolver>();
        var configuration = factory.Services.GetRequiredService<IConfiguration>();
        var httpOptions = factory.Services.GetRequiredService<IOptionsMonitor<HttpClientFactoryOptions>>();

        Assert.IsType<CommunityMembershipStore>(resolver);
        Assert.Same(resolver, scope.ServiceProvider.GetRequiredService<ICommunityMembershipProjection>());
        Assert.False(configuration.GetSection("ToolLibrary").Exists());
        Assert.Empty(httpOptions.Get(nameof(ICommunityResolver)).HttpClientActions);
        Assert.Empty(httpOptions.Get(typeof(CommunityMembershipStore).Name).HttpClientActions);
        Assert.DoesNotContain(
            typeof(CommunityMembershipStore).GetConstructors().SelectMany(c => c.GetParameters()),
            p => p.ParameterType == typeof(HttpClient));
    }

    private static string RepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "TSQR.Autheo.slnx")))
                return current.FullName;
            current = current.Parent;
        }

        throw new DirectoryNotFoundException("TSQR.Autheo.slnx was not found above " + AppContext.BaseDirectory);
    }

    private static string CreatePublicKeyPem()
    {
        using var rsa = RSA.Create(2048);
        return rsa.ExportSubjectPublicKeyInfoPem();
    }
}
