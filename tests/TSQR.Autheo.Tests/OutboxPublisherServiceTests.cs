using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using TSQR.Autheo.Infrastructure.Dapper;
using TSQR.Autheo.WebApi.Messaging;
using TSQR.Common.Messaging;

namespace TSQR.Autheo.Tests;

public class OutboxPublisherServiceTests
{
    private sealed class FakeOutboxStore : IOutboxStore
    {
        private readonly object _gate = new();
        private readonly List<OutboxMessage> _pending = [];
        public List<Guid> Processed { get; } = [];
        public List<(Guid EventId, string Error)> Failed { get; } = [];
        public int DequeueCalls { get; private set; }
        public int FailDequeues { get; set; }

        public void Add(OutboxMessage message)
        {
            lock (_gate) _pending.Add(message);
        }

        public Task EnqueueAsync(OutboxMessage message, CancellationToken cancellationToken = default)
        {
            Add(message);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyCollection<OutboxMessage>> DequeueAsync(
            int batchSize, CancellationToken cancellationToken = default)
        {
            lock (_gate)
            {
                DequeueCalls++;
                if (DequeueCalls <= FailDequeues)
                    throw new InvalidOperationException("The database is unreachable.");
                IReadOnlyCollection<OutboxMessage> due = _pending
                    .Where(m => !Processed.Contains(m.EventId) && Failed.All(f => f.EventId != m.EventId))
                    .Take(batchSize)
                    .ToList();
                return Task.FromResult(due);
            }
        }

        public Task MarkProcessedAsync(Guid eventId, CancellationToken cancellationToken = default)
        {
            lock (_gate) Processed.Add(eventId);
            return Task.CompletedTask;
        }

        public Task MarkFailedAsync(Guid eventId, string error, CancellationToken cancellationToken = default)
        {
            lock (_gate) Failed.Add((eventId, error));
            return Task.CompletedTask;
        }
    }

    private sealed class FakeTransport : IIntegrationEventTransport
    {
        public List<Guid> Published { get; } = [];
        public HashSet<Guid> Failing { get; } = [];

        public Task PublishAsync(OutboxMessage message, CancellationToken cancellationToken = default)
        {
            if (Failing.Contains(message.EventId))
                throw new InvalidOperationException("The broker refused the message.");
            lock (Published) Published.Add(message.EventId);
            return Task.CompletedTask;
        }
    }

    private sealed class CountingUnitOfWork : ISqlUnitOfWork
    {
        public static int Commits;

        public ISqlConnection Connection => throw new NotSupportedException();

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref Commits);
            return Task.FromResult(0);
        }
    }

    private static OutboxMessage Message(string type = "TSQR.Autheo.Tests.Probe") =>
        new(Guid.NewGuid(), type, "{}", DateTime.UtcNow, 0, null!);

    private static OutboxPublisherService Create(FakeOutboxStore store, FakeTransport transport)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IOutboxStore>(store);
        services.AddSingleton<IIntegrationEventTransport>(transport);
        services.AddScoped<ISqlUnitOfWork, CountingUnitOfWork>();
        var provider = services.BuildServiceProvider();
        return new OutboxPublisherService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            TimeProvider.System,
            NullLogger<OutboxPublisherService>.Instance);
    }

    private static async Task<bool> UntilAsync(Func<bool> condition, int seconds = 20)
    {
        var deadline = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
                return true;
            await Task.Delay(20);
        }

        return condition();
    }

    [Fact]
    public async Task Publishes_a_due_message_and_marks_it_processed()
    {
        var store = new FakeOutboxStore();
        var transport = new FakeTransport();
        var message = Message();
        store.Add(message);
        var service = Create(store, transport);

        await service.StartAsync(CancellationToken.None);
        var processed = await UntilAsync(() => store.Processed.Contains(message.EventId));
        await service.StopAsync(CancellationToken.None);

        Assert.True(processed);
        Assert.Equal([message.EventId], transport.Published);
        Assert.Empty(store.Failed);
    }

    [Fact]
    public async Task Stores_the_error_and_continues_with_the_next_message_when_one_publish_fails()
    {
        var store = new FakeOutboxStore();
        var transport = new FakeTransport();
        var first = Message();
        var second = Message();
        store.Add(first);
        store.Add(second);
        transport.Failing.Add(first.EventId);
        var service = Create(store, transport);

        await service.StartAsync(CancellationToken.None);
        var done = await UntilAsync(() => store.Processed.Contains(second.EventId));
        await service.StopAsync(CancellationToken.None);

        Assert.True(done);
        var failure = Assert.Single(store.Failed);
        Assert.Equal(first.EventId, failure.EventId);
        Assert.Contains("refused", failure.Error);
        Assert.DoesNotContain(first.EventId, store.Processed);
        Assert.Equal([second.EventId], transport.Published);
    }

    [Fact]
    public async Task Keeps_polling_when_the_outbox_read_fails()
    {
        var store = new FakeOutboxStore { FailDequeues = 1 };
        var transport = new FakeTransport();
        var message = Message();
        store.Add(message);
        var service = Create(store, transport);

        await service.StartAsync(CancellationToken.None);
        var processed = await UntilAsync(() => store.Processed.Contains(message.EventId), seconds: 30);
        await service.StopAsync(CancellationToken.None);

        Assert.True(processed);
        Assert.True(store.DequeueCalls >= 2);
    }

    [Fact]
    public async Task Does_not_block_the_start_of_the_host()
    {
        var store = new FakeOutboxStore { FailDequeues = 1000 };
        var service = Create(store, new FakeTransport());

        var start = service.StartAsync(CancellationToken.None);
        var completed = await Task.WhenAny(start, Task.Delay(TimeSpan.FromSeconds(5)));
        await service.StopAsync(CancellationToken.None);

        Assert.Same(start, completed);
        await start;
    }
}
