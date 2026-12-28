using Microsoft.Extensions.Logging;
using TSQR.Autheo.Application.Services;
using TSQR.Common.Messaging;

namespace TSQR.Autheo.Application.IntegrationEvents;

public sealed class MemberLeftCommunityHandler(
    ICommunityMembershipProjection projection,
    ILogger<MemberLeftCommunityHandler> logger) : IIntegrationEventHandler<MemberLeftCommunity>
{
    public async Task HandleAsync(MemberLeftCommunity integrationEvent, CancellationToken cancellationToken)
    {
        if (integrationEvent.UserId == Guid.Empty || integrationEvent.CommunityId is not > 0)
        {
            logger.LogWarning(
                "Skipping {EventType} {EventId} without a user or a positive community id",
                nameof(MemberLeftCommunity),
                integrationEvent.EventId);
        }
        else
        {
            await projection.ApplyLeftAsync(
                integrationEvent.UserId,
                integrationEvent.CommunityId.Value,
                integrationEvent.OccurredOn,
                cancellationToken);
        }
    }
}
