using Microsoft.Extensions.Logging;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Domain;
using TSQR.Common.Messaging;

namespace TSQR.Autheo.Application.IntegrationEvents;

public sealed class UserRegisteredHandler(
    IUserRepository users,
    AccountEmails accountEmails,
    TimeProvider timeProvider,
    ILogger<UserRegisteredHandler> logger) : IIntegrationEventHandler<UserRegistered>
{
    private static readonly TimeSpan RegistrationLifetime = TimeSpan.FromHours(24);

    public async Task HandleAsync(UserRegistered integrationEvent, CancellationToken cancellationToken)
    {
        if (integrationEvent.UserId == Guid.Empty)
        {
            logger.LogWarning(
                "Skipping {EventType} {EventId} without a user id",
                nameof(UserRegistered),
                integrationEvent.EventId);
            return;
        }

        var userId = integrationEvent.UserId;
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var occurredOn = DateTime.SpecifyKind(
            integrationEvent.OccurredOn.Kind == DateTimeKind.Local
                ? integrationEvent.OccurredOn.ToUniversalTime()
                : integrationEvent.OccurredOn,
            DateTimeKind.Utc);

        if (occurredOn + RegistrationLifetime <= now)
        {
            logger.LogWarning("Ignored stale {EventType} for user {UserId}", nameof(UserRegistered), userId);
            return;
        }

        if (await users.GetByIdAsync(new UserId(userId), cancellationToken) is not null)
        {
            logger.LogInformation("Ignored repeated {EventType} for user {UserId}", nameof(UserRegistered), userId);
            return;
        }

        var created = User.Register(
            new UserId(userId),
            integrationEvent.Email,
            integrationEvent.FullName,
            occurredOn < now ? occurredOn : now);
        if (created.IsFailure)
        {
            logger.LogWarning("Skipping {EventType} with invalid data for user {UserId}", nameof(UserRegistered), userId);
            return;
        }

        var user = created.Value;
        var holder = await users.GetByEmailAsync(user.Email, cancellationToken);
        if (holder is not null)
        {
            if (!holder.IsRegistrationExpired(now) || !await users.TryDeleteAsync(holder, cancellationToken))
            {
                logger.LogWarning(
                    "Skipping {EventType} for user {UserId}: the email is in use",
                    nameof(UserRegistered),
                    userId);
                return;
            }
        }

        if (!await users.TryAddAsync(user, cancellationToken))
        {
            logger.LogWarning(
                "Skipping {EventType} for user {UserId}: the account was not created",
                nameof(UserRegistered),
                userId);
            return;
        }

        await accountEmails.SendRegistrationLinkInTransactionAsync(user, cancellationToken);
        logger.LogInformation("Created the account of user {UserId} from {EventType}", userId, nameof(UserRegistered));
    }
}
