using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Infrastructure.Dapper;

namespace TSQR.Autheo.IntegrationTests;

[Collection(AutheoCollection.Name)]
public sealed class LoginAttemptWindowIntegrationTests(AutheoFixture fixture)
{
    [Fact]
    public async Task The_window_restarts_with_the_first_attempt_after_a_lock_ends()
    {
        var options = new AccountLockoutOptions
        {
            LockoutDuration = TimeSpan.FromMinutes(5),
            FailureWindow = TimeSpan.FromMinutes(15),
        };
        var start = new DateTimeOffset(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var clock = new ManualTimeProvider(start);
        var tracker = new DapperLoginAttemptTracker(fixture.ConnectionString, options, clock);
        var email = TestAccounts.NewEmail();

        for (var i = 0; i < options.MaxFailedAttempts; i++)
            Assert.True(tracker.TryBeginAttempt(email));
        Assert.False(tracker.TryBeginAttempt(email));

        clock.Advance(TimeSpan.FromMinutes(5));
        Assert.True(tracker.TryBeginAttempt(email));
        var second = clock.GetUtcNow();
        clock.Advance(TimeSpan.FromMinutes(10));
        Assert.True(tracker.TryBeginAttempt(email));

        Assert.Equal(2, await fixture.ScalarAsync<int?>(
            "SELECT failures FROM login_attempts WHERE email_key = @Key", ("Key", email)));
        Assert.Equal(second.UtcDateTime, await fixture.ScalarAsync<DateTime>(
            "SELECT window_start FROM login_attempts WHERE email_key = @Key", ("Key", email)));
    }

    [Fact]
    public async Task The_clean_up_removes_more_rows_than_one_batch()
    {
        var clock = new ManualTimeProvider(new DateTimeOffset(2031, 1, 1, 12, 0, 0, TimeSpan.Zero));
        var tracker = new DapperLoginAttemptTracker(fixture.ConnectionString, new AccountLockoutOptions(), clock);
        var prefix = $"stale-{Guid.NewGuid():N}";
        await fixture.ScalarAsync<long>(
            "WITH i AS (INSERT INTO login_attempts (email_key, failures, window_start) " +
            "SELECT @Prefix || g, 1, TIMESTAMPTZ '2000-01-01' FROM generate_series(1, 1500) g RETURNING 1) SELECT COUNT(*) FROM i",
            ("Prefix", prefix));

        tracker.TryBeginAttempt(TestAccounts.NewEmail());

        Assert.Equal(0, await fixture.ScalarAsync<long>(
            "SELECT COUNT(*) FROM login_attempts WHERE email_key LIKE @Pattern", ("Pattern", prefix + "%")));
    }
}
