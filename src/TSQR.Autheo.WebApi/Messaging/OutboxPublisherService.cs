using Microsoft.Extensions.Hosting;
using TSQR.Autheo.Infrastructure.Dapper;
using TSQR.Common.Messaging;

namespace TSQR.Autheo.WebApi.Messaging;

public sealed class OutboxPublisherService(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<OutboxPublisherService> logger) : BackgroundService
{
    private const int BatchSize = 50;
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await PublishDueAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Polling the outbox failed. Retrying in {Delay}.", PollInterval);
            }

            try
            {
                await Task.Delay(PollInterval, timeProvider, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task PublishDueAsync(CancellationToken cancellationToken)
    {
        IReadOnlyCollection<OutboxMessage> due;
        using (var scope = scopeFactory.CreateScope())
            due = await scope.ServiceProvider.GetRequiredService<IOutboxStore>().DequeueAsync(BatchSize, cancellationToken);

        foreach (var message in due)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var scope = scopeFactory.CreateScope();
            var store = scope.ServiceProvider.GetRequiredService<IOutboxStore>();
            var uow = scope.ServiceProvider.GetRequiredService<ISqlUnitOfWork>();
            try
            {
                await scope.ServiceProvider.GetRequiredService<IIntegrationEventTransport>()
                    .PublishAsync(message, cancellationToken);
                await store.MarkProcessedAsync(message.EventId, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Publishing outbox message {EventId} failed.", message.EventId);
                await store.MarkFailedAsync(message.EventId, ex.Message, cancellationToken);
            }

            await uow.SaveChangesAsync(cancellationToken);
        }
    }
}
