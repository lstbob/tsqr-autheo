using Microsoft.Extensions.DependencyInjection;
using TSQR.Autheo.Infrastructure.Dapper;
using TSQR.Common.Messaging;

namespace TSQR.Autheo.IntegrationTests;

[Collection(AutheoCollection.Name)]
public sealed class OutboxIntegrationTests(AutheoFixture fixture)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(60);

    private static async Task CommitCommandAsync(
        AutheoWebApplicationFactory factory, params OutboxProbeEvent[] events)
    {
        using var scope = factory.Services.CreateScope();
        var bus = scope.ServiceProvider.GetRequiredService<ICrossDomainEventBus>();
        foreach (var integrationEvent in events)
            await bus.PublishAsync(integrationEvent);
        await scope.ServiceProvider.GetRequiredService<ISqlUnitOfWork>().SaveChangesAsync();
    }

    private async Task<string> BindProbeQueueAsync()
    {
        var queue = "outbox-probe-" + Guid.NewGuid().ToString("N");
        await fixture.Broker.BindProbeQueueAsync(queue, OutboxProbeEvent.EventName);
        return queue;
    }

    private async Task<ReceivedMessage?> ReceiveAsync(string queue, Guid eventId)
    {
        var deadline = DateTime.UtcNow + Wait;
        while (DateTime.UtcNow < deadline)
        {
            var message = await fixture.Broker.ReceiveAsync(queue, TimeSpan.FromSeconds(5));
            if (message?.MessageId == eventId.ToString())
                return message;
        }

        return null;
    }

    private async Task<bool> WaitForAsync(string sql, Guid eventId)
    {
        var deadline = DateTime.UtcNow + Wait;
        while (DateTime.UtcNow < deadline)
        {
            if (await fixture.ScalarAsync<bool>(sql, ("Id", eventId)))
                return true;
            await Task.Delay(250);
        }

        return false;
    }

    [Fact]
    public async Task An_outbox_message_reaches_the_broker_and_is_marked_processed()
    {
        var queue = await BindProbeQueueAsync();
        var integrationEvent = OutboxProbeEvent.New("reaches the broker");

        await CommitCommandAsync(fixture.ProjectionFactory, integrationEvent);
        Assert.Equal(1, await fixture.ScalarAsync<long>(
            "SELECT COUNT(*) FROM OutboxMessages WHERE EventId = @Id", ("Id", integrationEvent.EventId)));

        var received = await ReceiveAsync(queue, integrationEvent.EventId);

        Assert.NotNull(received);
        Assert.Equal(OutboxProbeEvent.EventName, received.Type);
        Assert.Equal(OutboxProbeEvent.EventName, received.RoutingKey);
        Assert.Contains("reaches the broker", received.Body);
        Assert.True(await WaitForAsync(
            "SELECT ProcessedOn IS NOT NULL FROM OutboxMessages WHERE EventId = @Id", integrationEvent.EventId));
    }

    [Fact]
    public async Task A_command_writes_its_event_to_the_outbox_in_its_own_transaction()
    {
        var integrationEvent = OutboxProbeEvent.New();
        using var scope = fixture.Factory.Services.CreateScope();
        var bus = scope.ServiceProvider.GetRequiredService<ICrossDomainEventBus>();
        var uow = scope.ServiceProvider.GetRequiredService<ISqlUnitOfWork>();

        await bus.PublishAsync(integrationEvent);
        var visibleBeforeCommit = await fixture.ScalarAsync<long>(
            "SELECT COUNT(*) FROM OutboxMessages WHERE EventId = @Id", ("Id", integrationEvent.EventId));
        await uow.SaveChangesAsync();
        var row = await fixture.ScalarAsync<long>(
            "SELECT COUNT(*) FROM OutboxMessages WHERE EventId = @Id AND ProcessedOn IS NULL AND Attempts = 0",
            ("Id", integrationEvent.EventId));

        Assert.Equal(0, visibleBeforeCommit);
        Assert.Equal(1, row);
    }

    [Fact]
    public async Task A_rolled_back_command_leaves_no_outbox_message()
    {
        var integrationEvent = OutboxProbeEvent.New();
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var bus = scope.ServiceProvider.GetRequiredService<ICrossDomainEventBus>();
            var uow = scope.ServiceProvider.GetRequiredService<ISqlUnitOfWork>();
            await bus.PublishAsync(integrationEvent);

            await uow.RollbackAsync();
        }

        Assert.Equal(0, await fixture.ScalarAsync<long>(
            "SELECT COUNT(*) FROM OutboxMessages WHERE EventId = @Id", ("Id", integrationEvent.EventId)));
    }

    [Fact]
    public async Task A_failing_message_stores_the_error_and_the_next_message_is_published()
    {
        var queue = await BindProbeQueueAsync();
        var first = OutboxProbeEvent.New("first");
        var second = OutboxProbeEvent.New("second");
        fixture.ProjectionFactory.Probes.FailingEvents[first.EventId] = true;

        await CommitCommandAsync(fixture.ProjectionFactory, first, second);
        var received = await ReceiveAsync(queue, second.EventId);

        Assert.NotNull(received);
        Assert.True(await WaitForAsync(
            "SELECT ProcessedOn IS NOT NULL FROM OutboxMessages WHERE EventId = @Id", second.EventId));
        Assert.True(await WaitForAsync(
            "SELECT Attempts = 1 AND LastError IS NOT NULL AND ProcessedOn IS NULL FROM OutboxMessages WHERE EventId = @Id",
            first.EventId));
        Assert.Contains("refused", await fixture.ScalarAsync<string>(
            "SELECT LastError FROM OutboxMessages WHERE EventId = @Id", ("Id", first.EventId)));
    }
}
