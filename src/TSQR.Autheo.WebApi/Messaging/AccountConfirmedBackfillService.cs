using Microsoft.Extensions.Hosting;
using TSQR.Autheo.Application.Commands;
using TSQR.Common.Interactors;
using TSQR.Common.Results;

namespace TSQR.Autheo.WebApi.Messaging;

public sealed class AccountConfirmedBackfillService(
    IServiceScopeFactory scopeFactory,
    ILogger<AccountConfirmedBackfillService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        try
        {
            using var scope = scopeFactory.CreateScope();
            var result = await scope.ServiceProvider
                .GetRequiredService<IInteractor<PublishAccountConfirmedForExistingUsersCommand, Result<int>>>()
                .ExecuteAsync(new PublishAccountConfirmedForExistingUsersCommand(), stoppingToken);
            if (result.IsSuccess)
                logger.LogInformation("AccountConfirmed backfill finished for {Count} confirmed users.", result.Value);
            else
                logger.LogError("AccountConfirmed backfill failed: {Error}", result.Error.Message);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "AccountConfirmed backfill failed. It can be run again.");
        }
    }
}
