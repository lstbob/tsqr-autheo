using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using TSQR.Autheo.Application.Services;
using TSQR.Common.Messaging;

namespace TSQR.Autheo.IntegrationTests;

public sealed class BrokerProbes
{
    public ConcurrentQueue<(Guid EventId, string Consumer)> InboxChecks { get; } = new();
    public ConcurrentQueue<(Guid UserId, int CommunityId)> Applied { get; } = new();
    public ConcurrentDictionary<Guid, bool> FailingUsers { get; } = new();
    public ConcurrentDictionary<Guid, bool> FailingEvents { get; } = new();
    public ConcurrentQueue<Guid> PublishAttempts { get; } = new();

    public static void Decorate<T>(IServiceCollection services, Func<IServiceProvider, T, T> wrap)
        where T : class
    {
        var original = services.Last(d => d.ServiceType == typeof(T));
        services.Remove(original);
        services.Add(new ServiceDescriptor(
            typeof(T),
            sp =>
            {
                T inner = original.ImplementationFactory is not null
                    ? (T)original.ImplementationFactory(sp)
                    : (T)ActivatorUtilities.CreateInstance(sp, original.ImplementationType!);
                return wrap(sp, inner);
            },
            original.Lifetime));
    }
}

internal sealed class ProbingInboxStore(IInboxStore inner, BrokerProbes probes) : IInboxStore
{
    public Task<bool> TryBeginAsync(Guid eventId, string consumer, CancellationToken cancellationToken = default)
    {
        probes.InboxChecks.Enqueue((eventId, consumer));
        return inner.TryBeginAsync(eventId, consumer, cancellationToken);
    }
}

internal sealed class ProbingProjection(ICommunityMembershipProjection inner, BrokerProbes probes)
    : ICommunityMembershipProjection
{
    public async Task ApplyJoinedAsync(Guid userId, int communityId, DateTime joinedAt, CancellationToken ct = default)
    {
        probes.Applied.Enqueue((userId, communityId));
        await inner.ApplyJoinedAsync(userId, communityId, joinedAt, ct);
        if (probes.FailingUsers.ContainsKey(userId))
            throw new InvalidOperationException("Projection write failed for the test.");
    }

    public async Task ApplyLeftAsync(Guid userId, int communityId, DateTime leftAt, CancellationToken ct = default)
    {
        probes.Applied.Enqueue((userId, communityId));
        await inner.ApplyLeftAsync(userId, communityId, leftAt, ct);
        if (probes.FailingUsers.ContainsKey(userId))
            throw new InvalidOperationException("Projection write failed for the test.");
    }
}

internal sealed class ProbingTransport(IIntegrationEventTransport inner, BrokerProbes probes)
    : IIntegrationEventTransport
{
    public Task PublishAsync(OutboxMessage message, CancellationToken cancellationToken = default)
    {
        probes.PublishAttempts.Enqueue(message.EventId);
        if (probes.FailingEvents.ContainsKey(message.EventId))
            throw new InvalidOperationException("The broker refused the message in the test.");
        return inner.PublishAsync(message, cancellationToken);
    }
}
