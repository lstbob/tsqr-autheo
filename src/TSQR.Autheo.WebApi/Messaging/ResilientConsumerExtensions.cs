using Microsoft.Extensions.Hosting;

namespace TSQR.Autheo.WebApi.Messaging;

public static class ResilientConsumerExtensions
{
    private const string BrokerAssembly = "TSQR.Common.Messaging.RabbitMq";

    public static IServiceCollection MakeConsumerStartResilient(this IServiceCollection services)
    {
        var consumer = services.LastOrDefault(d =>
            d.ServiceType == typeof(IHostedService)
            && d.ImplementationType?.Assembly.GetName().Name == BrokerAssembly);
        if (consumer?.ImplementationType is not { } implementationType)
            return services;

        services.Remove(consumer);
        services.AddSingleton(implementationType);
        services.AddSingleton<IHostedService>(sp => new ResilientHostedService(
            (IHostedService)sp.GetRequiredService(implementationType),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<ResilientHostedService>>()));
        return services;
    }
}
