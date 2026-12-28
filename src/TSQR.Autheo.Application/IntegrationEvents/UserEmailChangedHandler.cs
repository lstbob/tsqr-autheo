using Microsoft.Extensions.Logging;
using TSQR.Autheo.Domain;
using TSQR.Common.Messaging;

namespace TSQR.Autheo.Application.IntegrationEvents;

public sealed class UserEmailChangedHandler(
    IUserRepository users,
    IPasswordResetTokenRepository resetTokens,
    ICrossDomainEventBus bus,
    TimeProvider timeProvider,
    ILogger<UserEmailChangedHandler> logger) : IIntegrationEventHandler<UserEmailChanged>
{
    public async Task HandleAsync(UserEmailChanged integrationEvent, CancellationToken cancellationToken)
    {
        if (integrationEvent.UserId == Guid.Empty)
        {
            logger.LogWarning(
                "Skipping {EventType} {EventId} without a user id",
                nameof(UserEmailChanged),
                integrationEvent.EventId);
            return;
        }

        var user = await users.GetByIdAsync(new UserId(integrationEvent.UserId), cancellationToken);
        if (user is null)
        {
            logger.LogWarning(
                "Skipping {EventType} {EventId} for unknown user {UserId}",
                nameof(UserEmailChanged),
                integrationEvent.EventId,
                integrationEvent.UserId);
            return;
        }

        if (integrationEvent.EmailVersion <= user.EmailVersion)
        {
            logger.LogInformation(
                "Ignored late {EventType} {EventId} for user {UserId}: version {EmailVersion} is not newer than {StoredEmailVersion}",
                nameof(UserEmailChanged),
                integrationEvent.EventId,
                integrationEvent.UserId,
                integrationEvent.EmailVersion,
                user.EmailVersion);
            return;
        }

        var normalized = User.NormalizeEmail(integrationEvent.NewEmail);
        var probe = User.Rehydrate(
            user.Id, user.Email, user.PasswordHash, user.FullName, user.Role, user.IsActive,
            user.IsEmailConfirmed, user.CreatedAt, user.UpdatedAt, user.LastLoginAt);
        if (probe.ApplyEmailFromIdentity(normalized, integrationEvent.EmailVersion).IsFailure)
        {
            logger.LogWarning(
                "Skipping {EventType} {EventId} with an invalid email for user {UserId}",
                nameof(UserEmailChanged),
                integrationEvent.EventId,
                integrationEvent.UserId);
            return;
        }

        if (normalized != user.Email)
        {
            var holder = await users.GetByEmailAsync(normalized, cancellationToken);
            if (holder is not null && holder.Id != user.Id
                && !await TryFreeExpiredRegistrationAsync(holder, cancellationToken))
            {
                var now = timeProvider.GetUtcNow().UtcDateTime;
                await bus.PublishAsync(
                    UserEmailChangeRejected.For(user.Id.Value, normalized, integrationEvent.EmailVersion, now),
                    cancellationToken);
                logger.LogWarning(
                    "Rejected {EventType} {EventId} for user {UserId}: the email is in use, version {EmailVersion}",
                    nameof(UserEmailChanged),
                    integrationEvent.EventId,
                    integrationEvent.UserId,
                    integrationEvent.EmailVersion);
                return;
            }
        }

        var previousEmail = user.Email;
        var applied = user.ApplyEmailFromIdentity(normalized, integrationEvent.EmailVersion);
        if (applied.IsSuccess && applied.Value)
        {
            await users.UpdateAsync(user, cancellationToken);
            if (normalized != previousEmail)
            {
                await resetTokens.RevokeAllForUserAsync(user.Id.Value, cancellationToken);
                logger.LogInformation(
                    "Revoked the open password links of user {UserId} after {EventType} {EventId}",
                    integrationEvent.UserId,
                    nameof(UserEmailChanged),
                    integrationEvent.EventId);
            }
        }
    }

    private async Task<bool> TryFreeExpiredRegistrationAsync(User holder, CancellationToken cancellationToken) =>
        holder.IsRegistrationExpired(timeProvider.GetUtcNow().UtcDateTime)
        && await users.TryDeleteAsync(holder, cancellationToken);
}
