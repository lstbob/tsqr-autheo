using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Infrastructure.Dapper;

namespace TSQR.Autheo.IntegrationTests;

[Collection(AutheoCollection.Name)]
public sealed class LoginAttemptTrackerIntegrationTests(AutheoFixture fixture)
{
    private static readonly AccountLockoutOptions Options = new();

    private static ManualTimeProvider NewClock() =>
        new(new DateTimeOffset(DateTimeOffset.UtcNow.UtcDateTime.Date, TimeSpan.Zero)
            + TimeSpan.FromSeconds((long)DateTimeOffset.UtcNow.TimeOfDay.TotalSeconds));

    private DapperLoginAttemptTracker NewTracker(TimeProvider time) =>
        new(fixture.ConnectionString, Options, time);

    private Task<int?> FailuresAsync(string key) =>
        fixture.ScalarAsync<int?>("SELECT failures FROM login_attempts WHERE email_key = @Key", ("Key", key));

    private async Task<long> RowsAsync(string key) =>
        await fixture.ScalarAsync<long>("SELECT COUNT(*) FROM login_attempts WHERE email_key = @Key", ("Key", key));

    [Fact]
    public void Two_trackers_sharing_one_database_admit_exactly_five_of_200_parallel_attempts()
    {
        var first = NewTracker(TimeProvider.System);
        var second = NewTracker(TimeProvider.System);
        var email = TestAccounts.NewEmail();
        var admitted = 0;

        Parallel.For(0, 200, new ParallelOptions { MaxDegreeOfParallelism = 32 }, i =>
        {
            var tracker = i % 2 == 0 ? first : second;
            if (tracker.TryBeginAttempt(email))
                Interlocked.Increment(ref admitted);
        });

        Assert.Equal(5, admitted);
        Assert.True(first.IsLockedOut(email));
        Assert.True(second.IsLockedOut(email));
    }

    [Fact]
    public async Task The_email_key_is_normalised()
    {
        var tracker = NewTracker(TimeProvider.System);
        var key = $"{Guid.NewGuid():N}@example.com";

        tracker.TryBeginAttempt($" {key.ToUpperInvariant()} ");
        tracker.TryBeginAttempt(key);

        Assert.Equal(1, await RowsAsync(key));
        Assert.Equal(2, await FailuresAsync(key));
        Assert.Equal(0, await RowsAsync(key.ToUpperInvariant()));
    }

    [Fact]
    public async Task Failures_outside_the_window_start_a_new_count()
    {
        var clock = NewClock();
        var tracker = NewTracker(clock);
        var email = TestAccounts.NewEmail();
        for (var i = 0; i < 4; i++)
            tracker.TryBeginAttempt(email);
        Assert.Equal(4, await FailuresAsync(email));

        clock.Advance(TimeSpan.FromMinutes(16));
        var admitted = tracker.TryBeginAttempt(email);

        Assert.True(admitted);
        Assert.False(tracker.IsLockedOut(email));
        Assert.Equal(1, await FailuresAsync(email));
    }

    [Fact]
    public void The_lock_is_kept_before_the_lockout_duration_ends()
    {
        var clock = NewClock();
        var tracker = NewTracker(clock);
        var email = TestAccounts.NewEmail();
        for (var i = 0; i < 5; i++)
            Assert.True(tracker.TryBeginAttempt(email));

        clock.Advance(TimeSpan.FromMinutes(14));

        Assert.False(tracker.TryBeginAttempt(email));
        Assert.True(tracker.IsLockedOut(email));
    }

    [Fact]
    public void The_lock_expires_after_the_lockout_duration()
    {
        var clock = NewClock();
        var tracker = NewTracker(clock);
        var email = TestAccounts.NewEmail();
        for (var i = 0; i < 5; i++)
            Assert.True(tracker.TryBeginAttempt(email));

        clock.Advance(TimeSpan.FromMinutes(15));

        Assert.True(tracker.TryBeginAttempt(email));
        Assert.False(tracker.IsLockedOut(email));
    }

    [Fact]
    public async Task Expired_rows_are_removed_by_the_clean_up()
    {
        var clock = NewClock();
        var tracker = NewTracker(clock);
        var stale = TestAccounts.NewEmail();
        await fixture.ExecuteAsync(
            "INSERT INTO login_attempts (email_key, failures, window_start, locked_until) VALUES (@Key, 0, @Start, @Until)",
            ("Key", stale), ("Start", clock.GetUtcNow().AddHours(-2)), ("Until", clock.GetUtcNow().AddHours(-1)));
        Assert.Equal(1, await RowsAsync(stale));

        tracker.TryBeginAttempt(TestAccounts.NewEmail());

        Assert.Equal(0, await RowsAsync(stale));
    }
}
