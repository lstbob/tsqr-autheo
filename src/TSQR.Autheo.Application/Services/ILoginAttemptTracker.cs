namespace TSQR.Autheo.Application.Services;

public interface ILoginAttemptTracker
{
    bool IsLockedOut(string email);
    void RecordFailure(string email);
    void Reset(string email);
}

public sealed class InMemoryLoginAttemptTracker(TimeProvider time) : ILoginAttemptTracker
{
    public const int MaxFailures = 5;
    public static readonly TimeSpan FailureWindow = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);
    public const int PurgeThreshold = 10_000;

    private readonly object _gate = new();
    private readonly Dictionary<string, Entry> _entries = [];

    public bool IsLockedOut(string email)
    {
        var now = time.GetUtcNow();
        lock (_gate)
            return _entries.TryGetValue(Key(email), out var e) && e.LockedUntil > now;
    }

    public void RecordFailure(string email)
    {
        var now = time.GetUtcNow();
        var key = Key(email);
        lock (_gate)
        {
            if (_entries.Count > PurgeThreshold)
            {
                var stale = _entries
                    .Where(kv => (kv.Value.LockedUntil is null || kv.Value.LockedUntil <= now)
                                 && now - kv.Value.WindowStart >= FailureWindow)
                    .Select(kv => kv.Key)
                    .ToList();
                foreach (var k in stale)
                    _entries.Remove(k);
            }

            if (!_entries.TryGetValue(key, out var entry))
            {
                entry = new Entry { WindowStart = now };
                _entries[key] = entry;
            }

            if (entry.LockedUntil is not null && entry.LockedUntil <= now)
            {
                entry.Failures = 0;
                entry.LockedUntil = null;
                entry.WindowStart = now;
            }
            else if (now - entry.WindowStart >= FailureWindow)
            {
                entry.Failures = 0;
                entry.WindowStart = now;
            }

            entry.Failures++;
            if (entry.Failures >= MaxFailures)
                entry.LockedUntil = now + LockoutDuration;
        }
    }

    public void Reset(string email)
    {
        lock (_gate)
            _entries.Remove(Key(email));
    }

    private static string Key(string email) => (email ?? "").Trim().ToLowerInvariant();

    private sealed class Entry
    {
        public int Failures { get; set; }
        public DateTimeOffset WindowStart { get; set; }
        public DateTimeOffset? LockedUntil { get; set; }
    }
}
