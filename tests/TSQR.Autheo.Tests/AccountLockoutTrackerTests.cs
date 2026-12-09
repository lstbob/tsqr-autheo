using TSQR.Autheo.Application.Services;

namespace TSQR.Autheo.Tests;

public class AccountLockoutTrackerTests
{
    private readonly ManualTimeProvider _time = new();

    private InMemoryLoginAttemptTracker NewTracker() =>
        new(new AccountLockoutOptions(), _time);

    [Fact]
    public void FifthFailureWithinWindow_LocksEmail()
    {
        var tracker = NewTracker();

        for (var i = 0; i < 4; i++)
            tracker.RecordFailure("a@example.com");
        Assert.False(tracker.IsLockedOut("a@example.com"));

        tracker.RecordFailure("a@example.com");
        Assert.True(tracker.IsLockedOut("a@example.com"));
        Assert.False(tracker.IsLockedOut("b@example.com"));
    }

    [Fact]
    public void FailuresOutsideWindow_AreNotCounted()
    {
        var tracker = NewTracker();
        for (var i = 0; i < 4; i++)
            tracker.RecordFailure("a@example.com");

        _time.Advance(TimeSpan.FromMinutes(16));
        tracker.RecordFailure("a@example.com");

        Assert.False(tracker.IsLockedOut("a@example.com"));
    }

    [Fact]
    public void LockExpiresAfterLockoutDuration()
    {
        var tracker = NewTracker();
        for (var i = 0; i < 5; i++)
            tracker.RecordFailure("a@example.com");

        _time.Advance(TimeSpan.FromMinutes(14));
        Assert.True(tracker.IsLockedOut("a@example.com"));

        _time.Advance(TimeSpan.FromMinutes(1));
        Assert.False(tracker.IsLockedOut("a@example.com"));
    }

    [Fact]
    public void Reset_ClearsFailures()
    {
        var tracker = NewTracker();
        for (var i = 0; i < 4; i++)
            tracker.RecordFailure("a@example.com");

        tracker.Reset("a@example.com");
        for (var i = 0; i < 4; i++)
            tracker.RecordFailure("a@example.com");

        Assert.False(tracker.IsLockedOut("a@example.com"));
    }

    [Fact]
    public void Email_IsNormalised()
    {
        var tracker = NewTracker();
        for (var i = 0; i < 5; i++)
            tracker.RecordFailure(i % 2 == 0 ? "A@Example.com" : "a@example.com");

        Assert.True(tracker.IsLockedOut("a@example.com"));
    }
}
