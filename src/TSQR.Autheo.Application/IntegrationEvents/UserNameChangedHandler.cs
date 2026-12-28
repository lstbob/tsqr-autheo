using Microsoft.Extensions.Logging;
using TSQR.Autheo.Domain;
using TSQR.Common.Messaging;

namespace TSQR.Autheo.Application.IntegrationEvents;

public sealed class UserNameChangedHandler(
    IUserRepository users,
    ILogger<UserNameChangedHandler> logger) : IIntegrationEventHandler<UserNameChanged>
{
    public async Task HandleAsync(UserNameChanged integrationEvent, CancellationToken cancellationToken)
    {
        if (integrationEvent.UserId == Guid.Empty)
        {
            logger.LogWarning(
                "Skipping {EventType} {EventId} without a user id",
                nameof(UserNameChanged),
                integrationEvent.EventId);
            return;
        }

        var user = await users.GetByIdAsync(new UserId(integrationEvent.UserId), cancellationToken);
        if (user is null)
        {
            logger.LogWarning(
                "Skipping {EventType} {EventId} for unknown user {UserId}",
                nameof(UserNameChanged),
                integrationEvent.EventId,
                integrationEvent.UserId);
            return;
        }

        var applied = user.ApplyNameFromIdentity(integrationEvent.FullName, integrationEvent.NameVersion);
        if (applied.IsFailure)
        {
            logger.LogWarning(
                "Skipping {EventType} {EventId} with an invalid name for user {UserId}",
                nameof(UserNameChanged),
                integrationEvent.EventId,
                integrationEvent.UserId);
            return;
        }

        if (applied.Value)
            await users.UpdateAsync(user, cancellationToken);
    }
}
