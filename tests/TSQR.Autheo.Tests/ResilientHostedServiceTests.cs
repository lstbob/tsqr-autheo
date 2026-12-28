using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using TSQR.Autheo.WebApi.Messaging;

namespace TSQR.Autheo.Tests;

public class ResilientHostedServiceTests
{
    private sealed class RecordingTimeProvider : TimeProvider
    {
        private readonly List<RecordingTimer> _timers = [];

        public IReadOnlyList<TimeSpan> Delays => _timers.Select(t => t.DueTime).ToList();

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new RecordingTimer(callback, state, dueTime);
            lock (_timers) _timers.Add(timer);
            return timer;
        }

        public async Task FireNextAsync()
        {
            for (var i = 0; i < 2000; i++)
            {
                RecordingTimer? pending;
                lock (_timers) pending = _timers.FirstOrDefault(t => !t.Fired);
                if (pending is not null)
                {
                    pending.Fire();
                    return;
                }

                await Task.Delay(5);
            }

            throw new TimeoutException("No delay was started.");
        }
    }

    private sealed class RecordingTimer(TimerCallback callback, object? state, TimeSpan dueTime) : ITimer
    {
        public TimeSpan DueTime { get; } = dueTime;
        public bool Fired { get; private set; }

        public void Fire()
        {
            Fired = true;
            callback(state);
        }

        public bool Change(TimeSpan due, TimeSpan period) => true;
        public void Dispose() { }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FlakyHostedService(int failures, bool stopThrows = false) : IHostedService
    {
        public int StartCalls { get; private set; }
        public int StopCalls { get; private set; }

        public Task StartAsync(CancellationToken cancellationToken)
        {
            StartCalls++;
            if (StartCalls <= failures)
                throw new InvalidOperationException("The broker is unreachable.");
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            StopCalls++;
            if (stopThrows)
                throw new InvalidOperationException("The half-started consumer cannot be released.");
            return Task.CompletedTask;
        }
    }

    private static ResilientHostedService Create(FlakyHostedService inner, TimeProvider time) =>
        new(inner, time, NullLogger<ResilientHostedService>.Instance);

    [Fact]
    public async Task A_failing_start_is_retried_with_a_doubling_delay()
    {
        var inner = new FlakyHostedService(failures: 3);
        var time = new RecordingTimeProvider();
        var service = Create(inner, time);

        await service.StartAsync(CancellationToken.None);
        for (var i = 0; i < 3; i++)
            await time.FireNextAsync();
        await service.ExecuteTask!;

        Assert.Equal(
            [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4)],
            time.Delays);
        Assert.Equal(4, inner.StartCalls);
        Assert.Equal(3, inner.StopCalls);
    }

    [Fact]
    public async Task A_failing_release_of_a_half_started_consumer_does_not_end_the_retries()
    {
        var inner = new FlakyHostedService(failures: 2, stopThrows: true);
        var time = new RecordingTimeProvider();
        var service = Create(inner, time);

        await service.StartAsync(CancellationToken.None);
        await time.FireNextAsync();
        await time.FireNextAsync();
        await service.ExecuteTask!;

        Assert.True(service.ExecuteTask!.IsCompletedSuccessfully);
        Assert.Equal(3, inner.StartCalls);
        Assert.Equal(2, inner.StopCalls);
    }

    [Fact]
    public async Task The_delay_stops_growing_at_thirty_seconds()
    {
        var inner = new FlakyHostedService(failures: 7);
        var time = new RecordingTimeProvider();
        var service = Create(inner, time);

        await service.StartAsync(CancellationToken.None);
        for (var i = 0; i < 7; i++)
            await time.FireNextAsync();
        await service.ExecuteTask!;

        Assert.Equal(
            new[] { 1, 2, 4, 8, 16, 30, 30 }.Select(s => TimeSpan.FromSeconds(s)),
            time.Delays);
    }

    [Fact]
    public async Task No_exception_escapes_a_failing_start()
    {
        var inner = new FlakyHostedService(failures: 2);
        var time = new RecordingTimeProvider();
        var service = Create(inner, time);

        await service.StartAsync(CancellationToken.None);
        await time.FireNextAsync();
        await time.FireNextAsync();
        await service.ExecuteTask!;

        Assert.True(service.ExecuteTask!.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task A_successful_start_ends_the_loop()
    {
        var inner = new FlakyHostedService(failures: 0);
        var time = new RecordingTimeProvider();
        var service = Create(inner, time);

        await service.StartAsync(CancellationToken.None);
        await service.ExecuteTask!;

        Assert.Equal(1, inner.StartCalls);
        Assert.Empty(time.Delays);
    }

    [Fact]
    public async Task Cancellation_during_the_delay_ends_the_loop()
    {
        var inner = new FlakyHostedService(failures: 100);
        var time = new RecordingTimeProvider();
        var service = Create(inner, time);
        await service.StartAsync(CancellationToken.None);
        for (var i = 0; i < 400 && time.Delays.Count == 0; i++)
            await Task.Delay(5);

        await service.StopAsync(CancellationToken.None);

        Assert.True(service.ExecuteTask!.IsCompleted);
        Assert.Equal(1, inner.StartCalls);
        Assert.Equal(0, inner.StopCalls);
    }

    [Fact]
    public async Task StopAsync_stops_the_inner_service_after_a_successful_start()
    {
        var inner = new FlakyHostedService(failures: 0);
        var service = Create(inner, new RecordingTimeProvider());
        await service.StartAsync(CancellationToken.None);
        await service.ExecuteTask!;

        await service.StopAsync(CancellationToken.None);

        Assert.Equal(1, inner.StopCalls);
    }

    [Fact]
    public async Task The_publisher_start_is_repeated_with_a_delay_until_it_succeeds()
    {
        var publisher = new FlakyHostedService(failures: 2);
        var time = new RecordingTimeProvider();
        var service = Create(publisher, time);

        await service.StartAsync(CancellationToken.None);
        await time.FireNextAsync();
        await time.FireNextAsync();
        await service.ExecuteTask!;

        Assert.Equal([TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2)], time.Delays);
        Assert.Equal(3, publisher.StartCalls);
        Assert.True(service.ExecuteTask!.IsCompletedSuccessfully);
    }
}
