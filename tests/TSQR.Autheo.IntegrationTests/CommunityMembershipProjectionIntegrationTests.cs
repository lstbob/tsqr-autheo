using Npgsql;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Domain;
using TSQR.Common.Messaging;
using Microsoft.Extensions.DependencyInjection;
using static TSQR.Autheo.IntegrationTests.MembershipEvents;

namespace TSQR.Autheo.IntegrationTests;

[Collection(AutheoCollection.Name)]
public sealed class CommunityMembershipProjectionIntegrationTests(AutheoFixture fixture)
{
    private const string Consumer = "tsqr-autheo.community-membership";

    private AutheoWebApplicationFactory Factory => fixture.ProjectionFactory;

    private Task<long> MembershipRows(Guid userId, int communityId) =>
        fixture.ScalarAsync<long>(
            "SELECT COUNT(*) FROM community_memberships WHERE user_id = @U AND community_id = @C",
            ("U", userId), ("C", communityId));

    private Task<bool> IsActive(Guid userId, int communityId) =>
        fixture.ScalarAsync<bool>(
            "SELECT COALESCE(bool_or(left_at IS NULL), FALSE) FROM community_memberships WHERE user_id = @U AND community_id = @C",
            ("U", userId), ("C", communityId));

    private async Task<int?> ResolveAsync(Guid userId)
    {
        using var scope = Factory.Services.CreateScope();
        var resolver = scope.ServiceProvider.GetRequiredService<ICommunityResolver>();
        return await resolver.ResolveCommunityIdAsync(userId);
    }

    [Fact]
    public async Task Duplicate_join_is_applied_once()
    {
        var userId = Guid.NewGuid();
        var join = Joined(userId, 7, At(9));

        await HandleAsync(Factory, join);
        await HandleAsync(Factory, join);

        Assert.Equal(1, await MembershipRows(userId, 7));
        Assert.True(await IsActive(userId, 7));
        Assert.Equal(1, await fixture.ScalarAsync<long>(
            "SELECT COUNT(*) FROM processed_integration_events WHERE event_id = @E AND consumer = @C",
            ("E", join.EventId), ("C", Consumer)));
    }

    [Fact]
    public async Task Inbox_rejects_a_second_begin_for_the_same_event_and_consumer()
    {
        var eventId = Guid.NewGuid();

        using var scope = Factory.Services.CreateScope();
        var inbox = scope.ServiceProvider.GetRequiredService<IInboxStore>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var first = await inbox.TryBeginAsync(eventId, Consumer, CancellationToken.None);
        await unitOfWork.SaveChangesAsync();
        var second = await inbox.TryBeginAsync(eventId, Consumer, CancellationToken.None);
        await unitOfWork.SaveChangesAsync();
        var otherConsumer = await inbox.TryBeginAsync(eventId, Consumer + ".other", CancellationToken.None);
        await unitOfWork.SaveChangesAsync();

        Assert.True(first);
        Assert.False(second);
        Assert.True(otherConsumer);
    }

    [Fact]
    public async Task Redelivered_event_id_is_stopped_by_the_inbox_even_when_it_would_win_on_time()
    {
        var userId = Guid.NewGuid();
        var leaveId = Guid.NewGuid();
        await HandleAsync(Factory, Left(userId, 7, At(9), leaveId));
        await HandleAsync(Factory, Joined(userId, 7, At(10)));

        await HandleAsync(Factory, Left(userId, 7, At(10), leaveId));

        Assert.True(await IsActive(userId, 7));
        Assert.Equal(7, await ResolveAsync(userId));
    }

    [Fact]
    public async Task Leave_marks_the_membership_as_left()
    {
        var userId = Guid.NewGuid();
        await HandleAsync(Factory, Joined(userId, 7, At(9)));

        await HandleAsync(Factory, Left(userId, 7, At(10)));

        Assert.False(await IsActive(userId, 7));
        Assert.Equal(1, await MembershipRows(userId, 7));
        Assert.Null(await ResolveAsync(userId));
    }

    [Fact]
    public async Task Older_join_after_newer_leave_is_ignored()
    {
        var userId = Guid.NewGuid();
        await HandleAsync(Factory, Left(userId, 7, At(10)));

        await HandleAsync(Factory, Joined(userId, 7, At(9)));

        Assert.False(await IsActive(userId, 7));
        Assert.Null(await ResolveAsync(userId));
    }

    [Fact]
    public async Task Older_leave_after_newer_join_is_ignored()
    {
        var userId = Guid.NewGuid();
        await HandleAsync(Factory, Joined(userId, 7, At(10)));

        await HandleAsync(Factory, Left(userId, 7, At(9)));

        Assert.True(await IsActive(userId, 7));
        Assert.Equal(7, await ResolveAsync(userId));
    }

    [Fact]
    public async Task Most_recent_active_membership_wins()
    {
        var userId = Guid.NewGuid();
        await HandleAsync(Factory, Joined(userId, 3, At(9)));
        await HandleAsync(Factory, Joined(userId, 5, At(10)));

        Assert.Equal(5, await ResolveAsync(userId));

        await HandleAsync(Factory, Left(userId, 5, At(11)));

        Assert.Equal(3, await ResolveAsync(userId));
    }

    [Fact]
    public async Task User_without_membership_resolves_to_no_community()
    {
        Assert.Null(await ResolveAsync(Guid.NewGuid()));
    }

    [Theory]
    [InlineData(false, 7)]
    [InlineData(true, null)]
    [InlineData(true, 0)]
    public async Task Event_without_user_or_community_is_recorded_without_a_membership(bool hasUser, int? communityId)
    {
        var userId = hasUser ? Guid.NewGuid() : Guid.Empty;
        var join = Joined(userId, communityId, At(9));

        await HandleAsync(Factory, join);

        Assert.Equal(1, await fixture.ScalarAsync<long>(
            "SELECT COUNT(*) FROM processed_integration_events WHERE event_id = @E",
            ("E", join.EventId)));
        Assert.Equal(0, await fixture.ScalarAsync<long>(
            "SELECT COUNT(*) FROM community_memberships WHERE user_id = @U", ("U", userId)));
    }

    [Fact]
    public async Task Backfill_imports_tool_lib_member_accounts_and_is_rerunnable()
    {
        const string toolLibraryDatabase = "tsqr_tool_library";
        var importedUser = Guid.NewGuid();
        var leftUser = Guid.NewGuid();
        await CreateToolLibraryAsync(toolLibraryDatabase, importedUser, leftUser);
        await HandleAsync(Factory, Joined(leftUser, 4, At(8)));
        await HandleAsync(Factory, Left(leftUser, 4, At(9)));

        var script = Path.Combine(
            InitScriptLocator.FindRepositoryRoot(), "scripts", "backfill-community-memberships.sh");
        await fixture.CopyToContainerAsync(
            await File.ReadAllBytesAsync(script), "/tmp/backfill-community-memberships.sh");

        for (var run = 1; run <= 2; run++)
        {
            var result = await fixture.ExecInContainerAsync(
                "env",
                $"TOOL_LIB_DATABASE_URL=postgresql://postgres:postgres@localhost:5432/{toolLibraryDatabase}",
                "AUTHEO_DATABASE_URL=postgresql://postgres:postgres@localhost:5432/tsqr_autheo",
                "bash", "/tmp/backfill-community-memberships.sh");
            Assert.True(result.ExitCode == 0, $"Backfill run {run} failed: {result.Stderr} {result.Stdout}");

            Assert.Equal(1, await MembershipRows(importedUser, 4));
            Assert.True(await IsActive(importedUser, 4));
            Assert.Equal(1, await MembershipRows(leftUser, 4));
            Assert.False(await IsActive(leftUser, 4));
        }

        Assert.Equal(4, await ResolveAsync(importedUser));
        Assert.Null(await ResolveAsync(leftUser));
    }

    private async Task CreateToolLibraryAsync(string database, Guid importedUser, Guid leftUser)
    {
        var exists = await fixture.ScalarAsync<bool>(
            "SELECT EXISTS (SELECT 1 FROM pg_database WHERE datname = @N)", ("N", database));
        if (!exists)
            await fixture.ExecuteAsync($"CREATE DATABASE {database}");

        var builder = new NpgsqlConnectionStringBuilder(fixture.ConnectionString) { Database = database };
        await using var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            CREATE TABLE IF NOT EXISTS Members (Id INTEGER PRIMARY KEY, CommunityId INTEGER NULL, StartDate DATE NULL);
            CREATE TABLE IF NOT EXISTS MemberAccounts (MemberId INTEGER NOT NULL, AuthSubject UUID NOT NULL);
            TRUNCATE Members, MemberAccounts;
            INSERT INTO Members (Id, CommunityId, StartDate) VALUES
                (1, 4, DATE '2020-01-01'), (2, 4, DATE '2020-01-01'), (3, NULL, NULL), (4, 0, NULL);
            INSERT INTO MemberAccounts (MemberId, AuthSubject) VALUES
                (1, @Imported), (2, @Left), (3, gen_random_uuid()), (4, gen_random_uuid());
            """,
            connection);
        command.Parameters.AddWithValue("Imported", importedUser);
        command.Parameters.AddWithValue("Left", leftUser);
        await command.ExecuteNonQueryAsync();
    }
}
