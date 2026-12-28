using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using TSQR.Autheo.Application.Commands;
using TSQR.Autheo.WebApi.Messaging;
using TSQR.Common.Interactors;
using TSQR.Common.Results;

namespace TSQR.Autheo.Tests;

public class AccountConfirmedBackfillServiceTests
{
    private sealed class StubInteractor(Func<Result<int>> run)
        : IInteractor<PublishAccountConfirmedForExistingUsersCommand, Result<int>>
    {
        public int Calls { get; private set; }

        public Task<Result<int>> ExecuteAsync(
            PublishAccountConfirmedForExistingUsersCommand command, CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult(run());
        }
    }

    private static async Task RunAsync(StubInteractor interactor)
    {
        var services = new ServiceCollection();
        services.AddScoped<IInteractor<PublishAccountConfirmedForExistingUsersCommand, Result<int>>>(_ => interactor);
        using var provider = services.BuildServiceProvider();
        var service = new AccountConfirmedBackfillService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<AccountConfirmedBackfillService>.Instance);

        await service.StartAsync(CancellationToken.None);
        await service.ExecuteTask!;
        await service.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Runs_the_backfill_once()
    {
        var interactor = new StubInteractor(() => 3);

        await RunAsync(interactor);

        Assert.Equal(1, interactor.Calls);
    }

    [Fact]
    public async Task A_failing_backfill_does_not_throw()
    {
        var interactor = new StubInteractor(() => throw new InvalidOperationException("boom"));

        await RunAsync(interactor);

        Assert.Equal(1, interactor.Calls);
    }
}
