using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Domain;
using TSQR.Autheo.Infrastructure.Dapper;
using TSQR.Autheo.Infrastructure.Dapper.Repositories;

namespace TSQR.Autheo.IntegrationTests;

public sealed class AutheoWebApplicationFactory(string connectionString, TestSigningKey signingKey)
    : WebApplicationFactory<Program>
{
    public const string InternalApiKey = "integration-test-internal-key";

    public CapturingEmailSender EmailSender { get; } = new();
    public FixedCommunityResolver CommunityResolver { get; } = new();
    public StaleRowSwitch StaleRow { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:DefaultConnection", connectionString);
        builder.UseSetting("Jwt:PrivateKeyBase64", signingKey.PrivateKeyBase64);
        builder.UseSetting("Jwt:PublicKeyBase64", signingKey.PublicKeyBase64);
        builder.UseSetting("Jwt:KeyId", signingKey.KeyId);
        builder.UseSetting("InternalApi:Key", InternalApiKey);
        builder.UseSetting("ToolLibrary:BaseUrl", "");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(EmailSender);

            services.RemoveAll<ICommunityResolver>();
            services.AddSingleton<ICommunityResolver>(CommunityResolver);

            services.RemoveAll<IUserRepository>();
            services.AddScoped<IUserRepository>(sp => new StaleRowUserRepository(
                new UserRepository(sp.GetRequiredService<ISqlUnitOfWork>()),
                StaleRow,
                connectionString));
        });
    }
}
