using Microsoft.Extensions.Options;
using TSQR.Autheo.Application.IntegrationEvents;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Domain;
using TSQR.Common.Interactors;
using TSQR.Common.Messaging;
using TSQR.Common.Results;

namespace TSQR.Autheo.Application.Commands;

public record PublishAccountConfirmedForExistingUsersCommand;

public sealed class PublishAccountConfirmedForExistingUsersHandler(
    IConfirmedAccountReader reader,
    ICrossDomainEventBus bus,
    IUnitOfWork uow,
    TimeProvider timeProvider,
    IOptions<AccountConfirmedBackfillOptions> options)
    : IInteractor<PublishAccountConfirmedForExistingUsersCommand, Result<int>>
{
    public async Task<Result<int>> ExecuteAsync(
        PublishAccountConfirmedForExistingUsersCommand command, CancellationToken ct = default)
    {
        var batchSize = options.Value.BatchSize;
        var after = Guid.Empty;
        var total = 0;
        while (true)
        {
            var batch = await reader.ListAfterAsync(after, batchSize, ct);
            if (batch.Count == 0)
                return total;

            var now = timeProvider.GetUtcNow().UtcDateTime;
            foreach (var account in batch)
                await bus.PublishAsync(AccountConfirmed.For(account.UserId, account.Email, account.FullName, now), ct);
            await uow.SaveChangesAsync(ct);

            total += batch.Count;
            after = batch[^1].UserId;
        }
    }
}
