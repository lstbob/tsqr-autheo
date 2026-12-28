using System.IdentityModel.Tokens.Jwt;
using static TSQR.Autheo.IntegrationTests.MembershipEvents;

namespace TSQR.Autheo.IntegrationTests;

[Collection(AutheoCollection.Name)]
public sealed class BrokerConsumerIntegrationTests(AutheoFixture fixture)
{
    private AutheoWebApplicationFactory Factory => fixture.ProjectionFactory;

    private Task<long> InboxRows(Guid eventId) =>
        fixture.ScalarAsync<long>(
            "SELECT COUNT(*) FROM processed_integration_events WHERE event_id = @E AND consumer = @C",
            ("E", eventId), ("C", Consumer));

    private Task<long> MembershipRows(Guid userId, int communityId) =>
        fixture.ScalarAsync<long>(
            "SELECT COUNT(*) FROM community_memberships WHERE user_id = @U AND community_id = @C",
            ("U", userId), ("C", communityId));

    private Task<bool> IsActive(Guid userId, int communityId) =>
        fixture.ScalarAsync<bool>(
            "SELECT COALESCE(bool_or(left_at IS NULL), FALSE) FROM community_memberships WHERE user_id = @U AND community_id = @C",
            ("U", userId), ("C", communityId));

    [Fact]
    public async Task A_delivered_MemberJoinedCommunity_is_recorded_with_its_inbox_row()
    {
        var account = await fixture.RegisterAccountAsync();
        var join = Joined(account.Id, 7, At(9));

        await HandleAsync(Factory, join);

        Assert.True(await IsActive(account.Id, 7));
        Assert.Equal(1, await InboxRows(join.EventId));
        using var client = fixture.CreateProjectionClient();
        var tokens = await TestAccounts.LoginAsync(client, account.Email, account.Password);
        Assert.Equal("7", new JwtSecurityTokenHandler().ReadJwtToken(tokens.AccessToken).Claims
            .Single(c => c.Type == "community_id").Value);
    }

    [Fact]
    public async Task A_delivered_MemberLeftCommunity_is_recorded_with_its_inbox_row()
    {
        var userId = Guid.NewGuid();
        await HandleAsync(Factory, Joined(userId, 7, At(9)));
        Assert.True(await IsActive(userId, 7));
        var leave = Left(userId, 7, At(10));

        await HandleAsync(Factory, leave);

        Assert.False(await IsActive(userId, 7));
        Assert.Equal(1, await MembershipRows(userId, 7));
        Assert.Equal(1, await InboxRows(leave.EventId));
    }

    [Fact]
    public async Task A_second_delivery_of_the_same_event_changes_nothing()
    {
        var userId = Guid.NewGuid();
        var join = Joined(userId, 7, At(9));
        await HandleAsync(Factory, join);
        var appliedBefore = Factory.Probes.Applied.Count(a => a.UserId == userId);

        await HandleAsync(Factory, join);

        Assert.Equal(appliedBefore, Factory.Probes.Applied.Count(a => a.UserId == userId));
        Assert.Equal(1, await MembershipRows(userId, 7));
        Assert.True(await IsActive(userId, 7));
        Assert.Equal(1, await InboxRows(join.EventId));
    }

    [Fact]
    public async Task One_delivery_has_one_inbox_check()
    {
        var join = Joined(Guid.NewGuid(), 7, At(9));

        await HandleAsync(Factory, join);

        var check = Assert.Single(Factory.Probes.InboxChecks, c => c.EventId == join.EventId);
        Assert.Equal("tsqr-autheo", check.Consumer);
        Assert.Equal(1, await InboxRows(join.EventId));
    }

    [Fact]
    public async Task A_failure_rolls_back_the_inbox_row_and_the_projection_change()
    {
        var userId = Guid.NewGuid();
        Factory.Probes.FailingUsers[userId] = true;
        var join = Joined(userId, 7, At(9));

        await PublishAsync(Factory, join);
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (Factory.Probes.Applied.Count(a => a.UserId == userId) < 2 && DateTime.UtcNow < deadline)
            await Task.Delay(100);

        Assert.True(Factory.Probes.Applied.Count(a => a.UserId == userId) >= 2);
        Assert.Equal(0, await InboxRows(join.EventId));
        Assert.Equal(0, await MembershipRows(userId, 7));
    }
}
