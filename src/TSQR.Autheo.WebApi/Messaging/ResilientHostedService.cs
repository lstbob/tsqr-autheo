using Microsoft.Extensions.Hosting;

namespace TSQR.Autheo.WebApi.Messaging;

public sealed class ResilientHostedService(
    IHostedService inner,
    TimeProvider timeProvider,
    ILogger<ResilientHostedService> logger) : BackgroundService
{
    private static readonly TimeSpan InitialDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan MaxDelay = TimeSpan.FromSeconds(30);

    private bool _started;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var delay = InitialDelay;
        var failedAttempt = false;
        while (!stoppingToken.IsCancellationRequested)
        {
            if (failedAttempt)
                await ReleaseAsync();

            try
            {
                await inner.StartAsync(stoppingToken);
                _started = true;
                return;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogWarning(
                    "The broker consumer did not start ({Reason}). Retrying in {Delay}.",
                    ex.GetType().Name,
                    delay);
                failedAttempt = true;
            }

            try
            {
                await Task.Delay(delay, timeProvider, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            delay = TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, MaxDelay.Ticks));
        }
    }

    private async Task ReleaseAsync()
    {
        try
        {
            await inner.StopAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Releasing the half-started broker consumer failed.");
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        if (_started)
            await inner.StopAsync(cancellationToken);
    }
}
