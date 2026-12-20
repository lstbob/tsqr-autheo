using Microsoft.Extensions.DependencyInjection;
using TSQR.Autheo.Application.IntegrationEvents;
using TSQR.Common.Messaging;

namespace TSQR.Autheo.IntegrationTests;

public static class MembershipEvents
{
    public static DateTime At(int hour) => new(2026, 1, 1, hour, 0, 0, DateTimeKind.Utc);

    public static MemberJoinedCommunity Joined(
        Guid userId, int? communityId, DateTime occurredOn, Guid? eventId = null) =>
        new()
        {
            EventId = eventId ?? Guid.NewGuid(),
            OccurredOn = occurredOn,
            CommunityId = communityId,
            UserId = userId,
        };

    public static MemberLeftCommunity Left(
        Guid userId, int? communityId, DateTime occurredOn, Guid? eventId = null) =>
        new()
        {
            EventId = eventId ?? Guid.NewGuid(),
            OccurredOn = occurredOn,
            CommunityId = communityId,
            UserId = userId,
        };

    public static async Task HandleAsync<TEvent>(AutheoWebApplicationFactory factory, TEvent integrationEvent)
        where TEvent : IntegrationEvent
    {
        using var scope = factory.Services.CreateScope();
        var handler = scope.ServiceProvider.GetRequiredService<IIntegrationEventHandler<TEvent>>();
        await handler.HandleAsync(integrationEvent, CancellationToken.None);
    }
}
