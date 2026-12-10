using System.Collections.Concurrent;

namespace TSQR.Autheo.Application.Services;

public interface ILoginAttemptTracker
{
    bool IsLockedOut(string email);
    bool TryBeginAttempt(string email);
    void Reset(string email);
}

public sealed class InMemoryLoginAttemptTracker(AccountLockoutOptions options, TimeProvider time)
    : ILoginAttemptTracker
{
    private sealed record Entry(int Failures, DateTimeOffset WindowStart, DateTimeOffset LockedUntil);

    private readonly ConcurrentDictionary<string, Entry> _entries = new();
    private readonly object _gate = new();
    private const int MaxEntries = 100_000;
    private DateTimeOffset _nextPrune = DateTimeOffset.MinValue;

    public bool IsLockedOut(string email) =>
        _entries.TryGetValue(Normalise(email), out var e) && e.LockedUntil > time.GetUtcNow();

    public bool TryBeginAttempt(string email)
    {
        lock (_gate)
        {
            var now = time.GetUtcNow();
            var key = Normalise(email);
            if (_entries.TryGetValue(key, out var current) && current.LockedUntil > now)
                return false;
            _entries[key] = Next(current, now);
            Prune(now);
            return true;
        }
    }

    public void Reset(string email) => _entries.TryRemove(Normalise(email), out _);

    private static string Normalise(string email) => email.Trim().ToLowerInvariant();

    private Entry Next(Entry? existing, DateTimeOffset now)
    {
        var failures = existing is null || now - existing.WindowStart >= options.FailureWindow
            ? 1
            : existing.Failures + 1;
        var windowStart = failures == 1 ? now : existing!.WindowStart;
        var lockedUntil = existing?.LockedUntil ?? DateTimeOffset.MinValue;
        if (failures >= options.MaxFailedAttempts)
        {
            lockedUntil = now + options.LockoutDuration;
            failures = 0;
        }
        return new Entry(failures, windowStart, lockedUntil);
    }

    private void Prune(DateTimeOffset now)
    {
        if (now < _nextPrune && _entries.Count < MaxEntries)
            return;
        _nextPrune = now + options.FailureWindow;
        foreach (var (key, e) in _entries)
        {
            if (e.LockedUntil <= now && now - e.WindowStart >= options.FailureWindow)
                _entries.TryRemove(new KeyValuePair<string, Entry>(key, e));
        }
    }
}
