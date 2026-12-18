using TSQR.Common.Messaging;

namespace TSQR.Autheo.Infrastructure.Dapper;

public sealed class DapperInboxStore(ISqlUnitOfWork uow) : IInboxStore
{
    public async Task<bool> TryBeginAsync(Guid eventId, string consumer, CancellationToken cancellationToken = default)
    {
        var affected = await uow.Connection.ExecuteAsync(
            @"INSERT INTO processed_integration_events (event_id, consumer)
              VALUES (@EventId, @Consumer)
              ON CONFLICT (event_id, consumer) DO NOTHING",
            new { EventId = eventId, Consumer = consumer });
        return affected == 1;
    }
}
