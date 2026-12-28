using Microsoft.Extensions.DependencyInjection;
using TSQR.Autheo.Application.Commands;
using TSQR.Common.Interactors;
using TSQR.Common.Results;

namespace TSQR.Autheo.IntegrationTests;

[Collection(AutheoCollection.Name)]
public sealed class AccountConfirmedBackfillAfterFirstPasswordIntegrationTests(AutheoFixture fixture)
{
    [Fact]
    public async Task Backfill_adds_nothing_for_a_user_whose_first_password_event_is_queued()
    {
        var account = await fixture.RegisterAccountAsync();

        using var scope = fixture.Factory.Services.CreateScope();
        var result = await scope.ServiceProvider
            .GetRequiredService<IInteractor<PublishAccountConfirmedForExistingUsersCommand, Result<int>>>()
            .ExecuteAsync(new PublishAccountConfirmedForExistingUsersCommand());

        Assert.True(result.IsSuccess);
        Assert.Equal(1, await fixture.ScalarAsync<long>(
            "SELECT COUNT(*) FROM OutboxMessages WHERE EventType = 'AccountConfirmed' AND Payload::text ILIKE '%' || @Id || '%'",
            ("Id", account.Id.ToString())));
    }
}
