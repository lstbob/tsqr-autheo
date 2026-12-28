using TSQR.Common.Messaging;

namespace TSQR.Autheo.Infrastructure.Dapper;

public sealed class DapperOutboxStore(ISqlUnitOfWork uow) : IOutboxStore
{
    private sealed record OutboxRow(
        Guid EventId, string EventType, string Payload, DateTime OccurredOn, int Attempts, string? LastError);

    public async Task EnqueueAsync(OutboxMessage message, CancellationToken cancellationToken = default)
    {
        await uow.Connection.ExecuteAsync(
            @"INSERT INTO OutboxMessages (EventId, EventType, Payload, OccurredOn, Attempts, LastError)
              VALUES (@EventId, @EventType, @Payload, @OccurredOn, @Attempts, @LastError)
              ON CONFLICT (EventId) DO NOTHING",
            new
            {
                message.EventId,
                message.EventType,
                message.Payload,
                message.OccurredOn,
                message.Attempts,
                message.LastError
            });
    }

    public async Task<IReadOnlyCollection<OutboxMessage>> DequeueAsync(
        int batchSize, CancellationToken cancellationToken = default)
    {
        var rows = await uow.Connection.QueryAsync<OutboxRow>(
            @"SELECT EventId, EventType, Payload, OccurredOn, Attempts, LastError
              FROM OutboxMessages
              WHERE ProcessedOn IS NULL AND NextAttemptOn <= now()
              ORDER BY OccurredOn
              LIMIT @BatchSize",
            new { BatchSize = batchSize });
        return rows
            .Select(r => new OutboxMessage(r.EventId, r.EventType, r.Payload, r.OccurredOn, r.Attempts, r.LastError!))
            .ToList();
    }

    public async Task MarkProcessedAsync(Guid eventId, CancellationToken cancellationToken = default)
    {
        await uow.Connection.ExecuteAsync(
            "UPDATE OutboxMessages SET ProcessedOn = now() WHERE EventId = @EventId",
            new { EventId = eventId });
    }

    public async Task MarkFailedAsync(Guid eventId, string error, CancellationToken cancellationToken = default)
    {
        await uow.Connection.ExecuteAsync(
            @"UPDATE OutboxMessages
              SET Attempts = Attempts + 1,
                  LastError = @Error,
                  NextAttemptOn = now() + make_interval(secs => LEAST(Attempts + 1, 10) * 30)
              WHERE EventId = @EventId",
            new { EventId = eventId, Error = error });
    }
}
