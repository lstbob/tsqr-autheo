using Dapper;
using Npgsql;
using TSQR.Autheo.Application.Services;

namespace TSQR.Autheo.Infrastructure.Dapper;

public sealed class DapperLoginAttemptTracker : ILoginAttemptTracker
{
    private const int PruneBatch = 1000;

    private const string BeginAttemptSql = """
        INSERT INTO login_attempts AS a (email_key, failures, window_start, locked_until)
        VALUES (@Key,
                CASE WHEN 1 >= @Max THEN 0 ELSE 1 END,
                @Now,
                CASE WHEN 1 >= @Max THEN @LockUntil ELSE NULL END)
        ON CONFLICT (email_key) DO UPDATE SET
            failures = CASE
                WHEN (CASE WHEN a.window_start <= @WindowCutoff THEN 1 ELSE a.failures + 1 END) >= @Max THEN 0
                WHEN a.window_start <= @WindowCutoff THEN 1
                ELSE a.failures + 1 END,
            window_start = CASE
                WHEN a.window_start <= @WindowCutoff OR a.failures = 0 THEN @Now
                ELSE a.window_start END,
            locked_until = CASE
                WHEN (CASE WHEN a.window_start <= @WindowCutoff THEN 1 ELSE a.failures + 1 END) >= @Max THEN @LockUntil
                ELSE a.locked_until END
        WHERE a.locked_until IS NULL OR a.locked_until <= @Now
        RETURNING 1
        """;

    private const string PruneSql = """
        DELETE FROM login_attempts
        WHERE email_key IN (
            SELECT email_key FROM login_attempts
            WHERE email_key <> @Key
              AND (locked_until IS NULL OR locked_until <= @Now)
              AND window_start <= @WindowCutoff
            LIMIT @Batch
            FOR UPDATE SKIP LOCKED)
        """;

    private readonly string _connectionString;
    private readonly AccountLockoutOptions _options;
    private readonly TimeProvider _time;
    private long _nextPruneTicks = DateTimeOffset.MinValue.UtcTicks;

    public DapperLoginAttemptTracker(string connectionString, AccountLockoutOptions options, TimeProvider time)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        _connectionString = connectionString;
        _options = options;
        _time = time;
    }

    public bool IsLockedOut(string email)
    {
        using var connection = new NpgsqlConnection(_connectionString);
        return connection.ExecuteScalar<bool>(
            "SELECT EXISTS (SELECT 1 FROM login_attempts WHERE email_key = @Key AND locked_until > @Now)",
            new { Key = Normalise(email), Now = _time.GetUtcNow() });
    }

    public bool TryBeginAttempt(string email)
    {
        var now = _time.GetUtcNow();
        var key = Normalise(email);
        using var connection = new NpgsqlConnection(_connectionString);
        var admitted = connection.ExecuteScalar<int?>(BeginAttemptSql, new
        {
            Key = key,
            Max = _options.MaxFailedAttempts,
            Now = now,
            LockUntil = now + _options.LockoutDuration,
            WindowCutoff = now - _options.FailureWindow,
        }) is not null;
        Prune(connection, key, now);
        return admitted;
    }

    public void Reset(string email)
    {
        using var connection = new NpgsqlConnection(_connectionString);
        connection.Execute("DELETE FROM login_attempts WHERE email_key = @Key", new { Key = Normalise(email) });
    }

    private static string Normalise(string email) => email.Trim().ToLowerInvariant();

    private void Prune(NpgsqlConnection connection, string key, DateTimeOffset now)
    {
        var next = Interlocked.Read(ref _nextPruneTicks);
        if (now.UtcTicks < next
            || Interlocked.CompareExchange(ref _nextPruneTicks, (now + _options.FailureWindow).UtcTicks, next) != next)
            return;
        int deleted;
        do
        {
            deleted = connection.Execute(PruneSql, new
            {
                Key = key,
                Now = now,
                WindowCutoff = now - _options.FailureWindow,
                Batch = PruneBatch,
            });
        }
        while (deleted >= PruneBatch);
    }
}
