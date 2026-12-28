using Microsoft.Extensions.Logging;
using TSQR.Autheo.Application.Services;
using TSQR.Common.Messaging;

namespace TSQR.Autheo.Application.IntegrationEvents;

public sealed class MemberJoinedCommunityHandler(
    ICommunityMembershipProjection projection,
    ILogger<MemberJoinedCommunityHandler> logger) : IIntegrationEventHandler<MemberJoinedCommunity>
{
    public async Task HandleAsync(MemberJoinedCommunity integrationEvent, CancellationToken cancellationToken)
    {
        if (integrationEvent.UserId == Guid.Empty || integrationEvent.CommunityId is not > 0)
        {
            logger.LogWarning(
                "Skipping {EventType} {EventId} without a user or a positive community id",
                nameof(MemberJoinedCommunity),
                integrationEvent.EventId);
        }
        else
        {
            await projection.ApplyJoinedAsync(
                integrationEvent.UserId,
                integrationEvent.CommunityId.Value,
                integrationEvent.OccurredOn,
                cancellationToken);
        }
    }
}
