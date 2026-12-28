using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using TSQR.Autheo.Application;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.WebApi.Messaging;

namespace TSQR.Autheo.Tests;

public class AccountConfirmedBackfillRegistrationTests
{
    private static readonly string VerifierPublicKeyPem = CreatePublicKeyPem();

    private static string CreatePublicKeyPem()
    {
        using var rsa = RSA.Create(2048);
        return rsa.ExportSubjectPublicKeyInfoPem();
    }

    private static IReadOnlyList<ServiceDescriptor> Build(string? enabled)
    {
        List<ServiceDescriptor> snapshot = [];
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
            builder.UseSetting("RabbitMq:Host", "");
            if (enabled is not null)
                builder.UseSetting("AccountConfirmedBackfill:Enabled", enabled);

            builder.ConfigureTestServices(services =>
            {
                snapshot.AddRange(services);
                foreach (var hosted in services
                             .Where(d => d.ServiceType == typeof(IHostedService)
                                         && (d.ImplementationType is null
                                             || d.ImplementationType.Assembly.GetName().Name!.StartsWith("TSQR")))
                             .ToList())
                    services.Remove(hosted);
            });
        });
        using var client = factory.CreateClient();
        return snapshot;
    }

    private static bool IsBackfill(ServiceDescriptor d) =>
        d.ImplementationType == typeof(AccountConfirmedBackfillService)
        || d.ServiceType == typeof(AccountConfirmedBackfillService);

    [Fact]
    public void Enabled_flag_registers_the_backfill_service()
    {
        var descriptors = Build("true");

        Assert.Contains(descriptors, d =>
            d.ServiceType == typeof(IHostedService) && d.ImplementationType == typeof(AccountConfirmedBackfillService));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("false")]
    [InlineData("")]
    public void Missing_or_false_flag_registers_no_backfill_service(string? enabled)
    {
        var descriptors = Build(enabled);

        Assert.DoesNotContain(descriptors, IsBackfill);
    }

    [Fact]
    public void Batch_size_below_one_fails_validation()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAutheoApplication();
        services.Configure<AccountConfirmedBackfillOptions>(o => o.BatchSize = 0);
        using var provider = services.BuildServiceProvider();

        Assert.Throws<OptionsValidationException>(
            () => provider.GetRequiredService<IOptions<AccountConfirmedBackfillOptions>>().Value);
    }
}
