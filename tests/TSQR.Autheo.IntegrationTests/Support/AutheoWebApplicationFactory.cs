using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Domain;
using TSQR.Autheo.Infrastructure.Dapper;
using TSQR.Autheo.Infrastructure.Dapper.Repositories;
using TSQR.Common.Messaging;

namespace TSQR.Autheo.IntegrationTests;

public sealed class AutheoWebApplicationFactory(
    string connectionString,
    TestSigningKey signingKey,
    bool useRoleGrants = false,
    bool useProjectionResolver = false,
    BrokerSettings? broker = null)
    : WebApplicationFactory<Program>
{
    public BrokerSettings? Broker => broker;
    public string ConnectionString => connectionString;
    public BrokerProbes Probes { get; } = new();

    public const string GatewayCredential = "integration-test-gateway-credential";
    public const string IdentityCredential = "integration-test-identity-credential";
    public const string IdentityGrantsKey = "integration-test-grants-key";

    public CapturingEmailSender EmailSender { get; } = new();
    public FixedCommunityResolver CommunityResolver { get; } = new();
    public StaleRowSwitch StaleRow { get; } = new();
    public StubIdentityGrantsHandler IdentityGrants { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:DefaultConnection", connectionString);
        builder.UseSetting("Jwt:PrivateKeyBase64", signingKey.PrivateKeyBase64);
        builder.UseSetting("Jwt:PublicKeyBase64", signingKey.PublicKeyBase64);
        builder.UseSetting("Jwt:KeyId", signingKey.KeyId);
        builder.UseSetting("ServiceCredentials:Gateway", GatewayCredential);
        builder.UseSetting("ServiceCredentials:Identity", IdentityCredential);
        builder.UseSetting("RabbitMq:Host", broker?.Host ?? "");
        if (broker is not null)
        {
            builder.UseSetting("RabbitMq:Port", broker.Port.ToString());
            builder.UseSetting("RabbitMq:User", broker.User);
            builder.UseSetting("RabbitMq:Password", broker.Password);
            builder.UseSetting("RabbitMq:VirtualHost", "/");
        }

        if (useRoleGrants)
        {
            builder.UseSetting("Identity:UseRoleGrants", "true");
            builder.UseSetting("Identity:BaseUrl", "http://identity.test/");
            builder.UseSetting("Identity:InternalApiKey", IdentityGrantsKey);
        }

        builder.ConfigureTestServices(services =>
        {
            if (useRoleGrants)
            {
                services.ConfigureAll<HttpClientFactoryOptions>(options =>
                    options.HttpMessageHandlerBuilderActions.Add(b =>
                    {
                        if (b.Name?.Contains("RoleGrantSource", StringComparison.Ordinal) == true)
                            b.PrimaryHandler = IdentityGrants;
                    }));
            }

            if (broker is not null)
            {
                BrokerProbes.Decorate<IInboxStore>(services, (_, inner) => new ProbingInboxStore(inner, Probes));
                BrokerProbes.Decorate<ICommunityMembershipProjection>(
                    services, (_, inner) => new ProbingProjection(inner, Probes));
                BrokerProbes.Decorate<IIntegrationEventTransport>(
                    services, (_, inner) => new ProbingTransport(inner, Probes));
            }

            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(EmailSender);

            if (!useProjectionResolver)
            {
                services.RemoveAll<ICommunityResolver>();
                services.AddSingleton<ICommunityResolver>(CommunityResolver);
            }

            services.RemoveAll<IUserRepository>();
            services.AddScoped<IUserRepository>(sp => new StaleRowUserRepository(
                new UserRepository(sp.GetRequiredService<ISqlUnitOfWork>()),
                StaleRow,
                connectionString));
        });
    }
}
