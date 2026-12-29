using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using TSQR.Autheo.Application.IntegrationEvents;
using TSQR.Autheo.Infrastructure.Dapper;
using TSQR.Autheo.WebApi.Messaging;
using TSQR.Common.Messaging;

namespace TSQR.Autheo.Tests;

public class BrokerRegistrationTests
{
    private const string BrokerAssembly = "TSQR.Common.Messaging.RabbitMq";
    private static readonly string VerifierPublicKeyPem = CreatePublicKeyPem();

    private sealed record Registrations(
        IReadOnlyList<ServiceDescriptor> Descriptors, IConfiguration Configuration);

    private static Registrations Build(string? host)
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
            builder.UseSetting("RabbitMq:Host", host ?? "");
            if (host is not null)
            {
                builder.UseSetting("RabbitMq:User", "dummy-user");
                builder.UseSetting("RabbitMq:Password", "dummy-password");
            }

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
        return new Registrations(snapshot, factory.Services.GetRequiredService<IConfiguration>());
    }

    private static bool FromBroker(ServiceDescriptor d) =>
        d.ServiceType.Assembly.GetName().Name == BrokerAssembly
        || d.ImplementationType?.Assembly.GetName().Name == BrokerAssembly;

    private static int HandlersOf<TEvent>(Registrations r) where TEvent : IntegrationEvent =>
        r.Descriptors.Count(d => d.ServiceType == typeof(IIntegrationEventHandler<TEvent>));

    [Fact]
    public void The_broker_host_is_configured()
    {
        var registrations = Build("broker.test");

        Assert.Equal("tsqr-autheo", registrations.Configuration["RabbitMq:Consumer:ServiceName"]);
        Assert.Contains(registrations.Descriptors, FromBroker);
        Assert.Equal(1, HandlersOf<MemberJoinedCommunity>(registrations));
        Assert.Equal(1, HandlersOf<MemberLeftCommunity>(registrations));
        Assert.Contains(registrations.Descriptors, d =>
            d.ServiceType == typeof(IHostedService) && d.ImplementationFactory is not null);
        Assert.DoesNotContain(registrations.Descriptors, d =>
            d.ServiceType == typeof(IHostedService)
            && d.ImplementationType?.Assembly.GetName().Name == BrokerAssembly);
        Assert.DoesNotContain(registrations.Descriptors, d =>
            d.ServiceType == typeof(IHostedService)
            && d.ImplementationType?.Name == "IntegrationEventConsumerService");
        Assert.Contains(registrations.Descriptors, d =>
            d.ServiceType == typeof(IIntegrationEventHandler<MemberJoinedCommunity>)
            && d.ImplementationType == typeof(MemberJoinedCommunityHandler));
        Assert.Contains(registrations.Descriptors, d =>
            d.ServiceType == typeof(IIntegrationEventHandler<MemberLeftCommunity>)
            && d.ImplementationType == typeof(MemberLeftCommunityHandler));
    }

    [Fact]
    public void The_consumer_has_a_handler_for_UserRegistered_only_with_a_broker_host()
    {
        var withHost = Build("broker.test");

        Assert.Equal(1, HandlersOf<UserRegistered>(withHost));
        Assert.Contains(withHost.Descriptors, d =>
            d.ServiceType == typeof(IIntegrationEventHandler<UserRegistered>)
            && d.ImplementationType == typeof(UserRegisteredHandler));

        var withoutHost = Build("");

        Assert.Equal(0, HandlersOf<UserRegistered>(withoutHost));
        Assert.DoesNotContain(withoutHost.Descriptors, FromBroker);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void No_broker_host_is_configured(string? host)
    {
        var registrations = Build(host ?? "");

        Assert.DoesNotContain(registrations.Descriptors, FromBroker);
        Assert.Equal(0, HandlersOf<MemberJoinedCommunity>(registrations));
        Assert.Equal(0, HandlersOf<MemberLeftCommunity>(registrations));
    }

    private static bool IsOutboxPublisher(ServiceDescriptor d) =>
        d.ServiceType == typeof(OutboxPublisherService)
        || d.ImplementationType == typeof(OutboxPublisherService);

    [Fact]
    public void With_a_broker_host_the_transport_and_the_outbox_publisher_are_registered()
    {
        var registrations = Build("broker.test");

        Assert.Contains(registrations.Descriptors, d => d.ServiceType == typeof(IIntegrationEventTransport));
        Assert.Contains(registrations.Descriptors, IsOutboxPublisher);
        Assert.Contains(registrations.Descriptors, d =>
            d.ServiceType == typeof(IHostedService)
            && d.ImplementationType == typeof(OutboxPublisherService));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Without_a_broker_host_no_broker_service_and_no_outbox_publisher_are_registered(string? host)
    {
        var registrations = Build(host ?? "");

        Assert.DoesNotContain(registrations.Descriptors, FromBroker);
        Assert.DoesNotContain(registrations.Descriptors, d => d.ServiceType == typeof(IIntegrationEventTransport));
        Assert.DoesNotContain(registrations.Descriptors, IsOutboxPublisher);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("broker.test")]
    public void The_outbox_store_and_the_event_bus_are_scoped_services(string? host)
    {
        var registrations = Build(host);

        Assert.Contains(registrations.Descriptors, d =>
            d.ServiceType == typeof(IOutboxStore)
            && d.Lifetime == ServiceLifetime.Scoped
            && d.ImplementationType == typeof(DapperOutboxStore));
        Assert.Contains(registrations.Descriptors, d =>
            d.ServiceType == typeof(ICrossDomainEventBus)
            && d.Lifetime == ServiceLifetime.Scoped
            && d.ImplementationType == typeof(OutboxCrossDomainEventBus));
    }

    private static string CreatePublicKeyPem()
    {
        using var rsa = RSA.Create(2048);
        return rsa.ExportSubjectPublicKeyInfoPem();
    }
}
