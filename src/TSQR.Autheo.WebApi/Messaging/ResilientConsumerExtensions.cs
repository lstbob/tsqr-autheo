using Microsoft.Extensions.Hosting;

namespace TSQR.Autheo.WebApi.Messaging;

public static class ResilientConsumerExtensions
{
    private const string BrokerAssembly = "TSQR.Common.Messaging.RabbitMq";

    public static IServiceCollection MakeConsumerStartResilient(this IServiceCollection services)
    {
        var broker = services.Where(d =>
            d.ServiceType == typeof(IHostedService)
            && d.ImplementationType?.Assembly.GetName().Name == BrokerAssembly).ToList();
        foreach (var descriptor in broker)
        {
            var implementationType = descriptor.ImplementationType!;
            services.Remove(descriptor);
            services.AddSingleton(implementationType);
            services.AddSingleton<IHostedService>(sp => new ResilientHostedService(
                (IHostedService)sp.GetRequiredService(implementationType),
                sp.GetRequiredService<TimeProvider>(),
                sp.GetRequiredService<ILogger<ResilientHostedService>>()));
        }

        return services;
    }
}
