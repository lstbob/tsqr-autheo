using System.Security.Claims;
using TSQR.Autheo.Application.Errors;
using TSQR.Autheo.Application.Services;
using TSQR.Common.Results;
using TSQR.Autheo.Domain;
using TSQR.Common.Messaging;

namespace TSQR.Autheo.Tests;

internal sealed class FakeUserRepository : IUserRepository
{
    public List<User> Users { get; } = [];
    public bool AddLosesRace { get; set; }
    public bool ReadCopies { get; set; }
    public Action<User>? AfterRead { get; set; }
    public int UpdateCount { get; private set; }
    public List<(UserId Id, DateTime At)> RecordLoginCalls { get; } = [];
    public List<(UserId Id, string ExpectedHash, string NewHash)> RehashCalls { get; } = [];

    public Task<User?> GetByIdAsync(
        UserId id,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Read(Users.FirstOrDefault(u => u.Id.Value == id.Value)));

    public Task<User?> GetByEmailAsync(
        string email,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Read(Users.FirstOrDefault(u => u.Email == email)));

    public Task<bool> TryAddAsync(
        User user,
        CancellationToken cancellationToken = default)
    {
        if (AddLosesRace)
            return Task.FromResult(false);

        Users.Add(user);
        return Task.FromResult(true);
    }

    public Task<bool> TryDeleteAsync(
        User user,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Users.Remove(user));

    public Task UpdateAsync(
        User user,
        CancellationToken cancellationToken = default)
    {
        UpdateCount++;
        var index = Users.FindIndex(u => u.Id.Value == user.Id.Value);
        if (index >= 0 && !ReferenceEquals(Users[index], user))
            Users[index] = Copy(user);

        return Task.CompletedTask;
    }

    public void ChangeFullName(UserId id, string fullName)
    {
        var index = Users.FindIndex(u => u.Id.Value == id.Value);
        var stored = Users[index];
        Users[index] = User.Rehydrate(
            stored.Id, stored.Email, stored.PasswordHash, fullName, stored.Role,
            stored.IsActive, stored.IsEmailConfirmed, stored.CreatedAt, stored.UpdatedAt,
            stored.LastLoginAt, stored.RowVersion, stored.EmailVersion, stored.NameVersion);
    }

    private static User Copy(User user) =>
        User.Rehydrate(
            user.Id, user.Email, user.PasswordHash, user.FullName, user.Role,
            user.IsActive, user.IsEmailConfirmed, user.CreatedAt, user.UpdatedAt,
            user.LastLoginAt, user.RowVersion, user.EmailVersion, user.NameVersion);

    public Task RecordLoginAsync(
        UserId id,
        DateTime at,
        CancellationToken cancellationToken = default)
    {
        RecordLoginCalls.Add((id, at));
        Users.FirstOrDefault(u => u.Id.Value == id.Value)?.RecordLogin(at);
        return Task.CompletedTask;
    }

    public Task<bool> TryRehashPasswordAsync(
        UserId id,
        string expectedHash,
        string newHash,
        DateTime at,
        CancellationToken cancellationToken = default)
    {
        RehashCalls.Add((id, expectedHash, newHash));
        var stored = Users.FirstOrDefault(u => u.Id.Value == id.Value);
        if (stored is null || stored.PasswordHash != expectedHash)
            return Task.FromResult(false);

        stored.ChangePassword(newHash);
        return Task.FromResult(true);
    }

    private User? Read(User? stored)
    {
        if (stored is null)
            return null;

        var result = ReadCopies
            ? User.Rehydrate(
                stored.Id, stored.Email, stored.PasswordHash, stored.FullName, stored.Role,
                stored.IsActive, stored.IsEmailConfirmed, stored.CreatedAt, stored.UpdatedAt,
                stored.LastLoginAt, stored.RowVersion, stored.EmailVersion, stored.NameVersion)
            : stored;
        AfterRead?.Invoke(stored);
        return result;
    }
}

internal static class TestUsers
{
    public static User Unconfirmed(string email, TimeSpan age) =>
        User.Rehydrate(
            new UserId(Guid.NewGuid()),
            email,
            "!",
            "Unconfirmed User",
            RoleName.Regular,
            isActive: true,
            isEmailConfirmed: false,
            createdAt: DateTime.UtcNow - age,
            updatedAt: DateTime.UtcNow - age,
            lastLoginAt: null);
}

internal sealed class FakeUnitOfWork : IUnitOfWork
{
    private int _saveCount;

    public int SaveCount => Volatile.Read(ref _saveCount);

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _saveCount);
        return Task.FromResult(0);
    }
}

internal sealed class FakePasswordHasher : IPasswordHasher
{
    public const string LegacyPrefix = "legacy:";

    public List<string> VerifiedHashes { get; } = [];

    public int VerifyCalls => VerifiedHashes.Count;

    public string DummyHash => "hashed:dummy-not-a-password";

    public string Hash(string password) => $"hashed:{password}";

    public bool Verify(string password, string storedHash)
    {
        VerifiedHashes.Add(storedHash);
        return storedHash == Hash(password) || storedHash == LegacyPrefix + password;
    }

    public bool NeedsRehash(string storedHash) =>
        storedHash.StartsWith(LegacyPrefix, StringComparison.Ordinal);
}

internal sealed class ManualTimeProvider : TimeProvider
{
    private DateTimeOffset _now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}

internal sealed class FakeEmailSender : IEmailSender
{
    public List<SentReset> Sent { get; } = [];
    public List<SentReset> RegistrationLinks { get; } = [];
    public List<string> AccountExists { get; } = [];
    public Exception? SendException { get; set; }

    public Task SendPasswordResetAsync(
        string email,
        string token,
        DateTime expiresAt,
        CancellationToken ct = default)
    {
        if (SendException is not null)
            throw SendException;

        Sent.Add(new SentReset(email, token, expiresAt));
        return Task.CompletedTask;
    }

    public Task SendRegistrationLinkAsync(
        string email,
        string token,
        DateTime expiresAt,
        CancellationToken ct = default)
    {
        if (SendException is not null)
            throw SendException;

        RegistrationLinks.Add(new SentReset(email, token, expiresAt));
        return Task.CompletedTask;
    }

    public Task SendAccountExistsAsync(string email, CancellationToken ct = default)
    {
        if (SendException is not null)
            throw SendException;

        AccountExists.Add(email);
        return Task.CompletedTask;
    }

    public sealed record SentReset(string Email, string Token, DateTime ExpiresAt);
}

internal sealed class FakePasswordResetTokenRepository : IPasswordResetTokenRepository
{
    public List<PasswordResetToken> Tokens { get; } = [];
    public int RevokeAllCount { get; private set; }

    public Task AddAsync(
        PasswordResetToken token,
        CancellationToken ct = default)
    {
        Tokens.Add(token);
        return Task.CompletedTask;
    }

    public Task<PasswordResetToken?> GetByTokenHashAsync(
        string tokenHash,
        CancellationToken ct = default) =>
        Task.FromResult(Tokens.FirstOrDefault(t => t.TokenHash == tokenHash));

    public Task UpdateAsync(
        PasswordResetToken token,
        CancellationToken ct = default) =>
        Task.CompletedTask;

    public Task RevokeAllForUserAsync(
        Guid userId,
        CancellationToken ct = default)
    {
        RevokeAllCount++;
        foreach (var token in Tokens.Where(t => t.UserId == userId && !t.IsUsed))
            token.MarkAsUsed();

        return Task.CompletedTask;
    }
}

internal sealed class FakeRefreshTokenRepository : IRefreshTokenRepository
{
    private readonly object _lock = new();
    private readonly List<RefreshToken> _tokens = [];
    private readonly TaskCompletionSource _replacementAdded =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _readCount;
    private int _gatedReadCount;

    /// <summary>
    /// When set, the first two token-hash reads wait until both callers have
    /// observed the same pre-rotation state. This models two concurrent
    /// requests reading the parent before either writes.
    /// </summary>
    public TaskCompletionSource? InitialReadGate { get; set; }

    public int AddCount { get; private set; }
    public int RotationAttempts { get; private set; }
    public int RevokeAllCount { get; private set; }

    public Task<int> RevokeAllForUserAsync(
        UserId userId,
        string revokedByIp,
        CancellationToken cancellationToken = default)
    {
        var revoked = 0;
        lock (_lock)
        {
            RevokeAllCount++;
            foreach (var token in _tokens.Where(t => t.UserId.Value == userId.Value && t.RevokedAt is null))
            {
                token.Revoke(revokedByIp);
                revoked++;
            }
        }

        return Task.FromResult(revoked);
    }

    public Task<RefreshToken?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            var token = _tokens.FirstOrDefault(t => t.Id.Value == id);
            return Task.FromResult(token is null ? null : Clone(token));
        }
    }

    public async Task<RefreshToken?> GetByTokenHashAsync(
        string tokenHash,
        CancellationToken cancellationToken = default)
    {
        RefreshToken? copy;
        lock (_lock)
        {
            var token = _tokens.FirstOrDefault(t => t.TokenHash == tokenHash);
            copy = token is null ? null : Clone(token);
        }

        await GateInitialReadAsync();
        return copy;
    }

    public Task AddAsync(
        RefreshToken token,
        CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            AddCount++;
            _tokens.Add(Clone(token));

            if (_tokens.Any(t => t.ReplacedByTokenHash == token.TokenHash))
                _replacementAdded.TrySetResult();
        }

        return Task.CompletedTask;
    }

    public async Task<bool> TryUpdateRotationAsync(
        RefreshToken token,
        CancellationToken cancellationToken = default)
    {
        bool success;
        bool awaitReplacement;

        lock (_lock)
        {
            RotationAttempts++;
            var index = _tokens.FindIndex(t => t.Id.Value == token.Id.Value);
            if (index < 0)
                return false;

            var stored = _tokens[index];
            success = stored.RevokedAt is null &&
                      stored.ReplacedByTokenHash is null &&
                      stored.RevokedReasonIsReuse is null;
            awaitReplacement = !success && stored.ReplacedByTokenHash is not null;

            if (success)
                _tokens[index] = Clone(token);
        }

        // In PostgreSQL the loser blocks on the parent row lock until the
        // winner commits its replacement. Wait for the replacement here so the
        // loser's family walk sees the winning child.
        if (awaitReplacement)
            await _replacementAdded.Task;

        return success;
    }

    public Task UpdateAsync(
        RefreshToken token,
        CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            var index = _tokens.FindIndex(t => t.Id.Value == token.Id.Value);
            if (index >= 0)
                _tokens[index] = Clone(token);
        }

        return Task.CompletedTask;
    }

    public IReadOnlyList<RefreshToken> Snapshot()
    {
        lock (_lock)
            return _tokens.Select(Clone).ToList();
    }

    private async Task GateInitialReadAsync()
    {
        var gate = InitialReadGate;
        if (gate is null)
            return;

        if (Interlocked.Increment(ref _readCount) > 2)
            return;

        if (Interlocked.Increment(ref _gatedReadCount) == 2)
            gate.TrySetResult();

        await gate.Task;
    }

    private static RefreshToken Clone(RefreshToken token) =>
        RefreshToken.Rehydrate(
            token.Id,
            token.UserId,
            token.TokenHash,
            token.ExpiresAt,
            token.CreatedAt,
            token.CreatedByIp,
            token.RevokedAt,
            token.RevokedByIp,
            token.ReplacedByTokenHash,
            token.RevokedReasonIsReuse);
}

internal sealed class FakeCommunityResolver : ICommunityResolver
{
    public int? CommunityId { get; set; }
    public List<Guid> RequestedUserIds { get; } = [];

    public Task<int?> ResolveCommunityIdAsync(
        Guid userId,
        CancellationToken ct = default)
    {
        RequestedUserIds.Add(userId);
        return Task.FromResult(CommunityId);
    }
}

internal sealed class FakeJwtTokenService : IJwtTokenService
{
    private int _issued;

    public int? LastCommunityId { get; private set; }
    public AccessGrants? LastGrants { get; private set; }

    public (string accessToken, DateTime expiresAt, string refreshToken) IssueAccessToken(
        User user,
        int? communityId,
        AccessGrants grants,
        string? createdByIp)
    {
        LastCommunityId = communityId;
        LastGrants = grants;
        var n = Interlocked.Increment(ref _issued);
        return ($"access-{n}", DateTime.UtcNow.AddMinutes(15), $"refresh-{n}-{Guid.NewGuid():N}");
    }

    public (string accessToken, DateTime expiresAt) IssueServiceToken(
        string sourceToken,
        string audience) =>
        ($"service-{Interlocked.Increment(ref _issued)}", DateTime.UtcNow.AddMinutes(5));

    public ClaimsPrincipal? ValidateAccessToken(
        string accessToken,
        string? expectedAudience = null) => null;

    public ClaimsPrincipal? ValidateExchangeToken(string accessToken) => null;
}

internal sealed class FakeRoleGrantSource : IRoleGrantSource
{
    public List<RoleGrant> Grants { get; } = [];
    public bool Fail { get; set; }
    public List<(string Subject, int? CommunityId)> Calls { get; } = [];

    public Task<Result<AccessGrants>> ResolveAsync(
        User user,
        int? communityId,
        CancellationToken ct = default)
    {
        Calls.Add((user.Id.Value.ToString(), communityId));
        if (Fail)
            return Task.FromResult<Result<AccessGrants>>(
                new DependencyUnavailableError("identity_unavailable", "Access grants are unavailable. Try again later."));

        return Task.FromResult<Result<AccessGrants>>(
            AccessGrants.Compose(Grants.ToArray(), communityId));
    }
}

internal static class TestGrants
{
    public static AccessGrants Legacy(User user)
    {
        var result = new StaticRoleGrantSource().ResolveAsync(user, null).GetAwaiter().GetResult();
        return result.Value;
    }
}

internal sealed class FakeInboxStore : IInboxStore
{
    private readonly HashSet<(Guid EventId, string Consumer)> _seen = [];

    public IReadOnlyCollection<(Guid EventId, string Consumer)> Recorded => _seen;

    public Task<bool> TryBeginAsync(
        Guid eventId,
        string consumer,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(_seen.Add((eventId, consumer)));
}

internal sealed class FakeCommunityMembershipProjection : ICommunityMembershipProjection
{
    public List<(Guid UserId, int CommunityId, DateTime At)> Joined { get; } = [];
    public List<(Guid UserId, int CommunityId, DateTime At)> Left { get; } = [];

    public Task ApplyJoinedAsync(
        Guid userId,
        int communityId,
        DateTime joinedAt,
        CancellationToken ct = default)
    {
        Joined.Add((userId, communityId, joinedAt));
        return Task.CompletedTask;
    }

    public Task ApplyLeftAsync(
        Guid userId,
        int communityId,
        DateTime leftAt,
        CancellationToken ct = default)
    {
        Left.Add((userId, communityId, leftAt));
        return Task.CompletedTask;
    }
}

internal sealed class FakeCrossDomainEventBus : ICrossDomainEventBus
{
    public List<IIntegrationEvent> Published { get; } = [];

    public Task PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken = default)
        where TEvent : class, IIntegrationEvent
    {
        Published.Add(integrationEvent);
        return Task.CompletedTask;
    }
}

internal sealed class FakeConfirmedAccountReader(IEnumerable<ConfirmedAccount> accounts) : IConfirmedAccountReader
{
    private readonly List<ConfirmedAccount> _accounts = accounts.OrderBy(a => a.UserId).ToList();

    public List<(Guid After, int Limit)> Calls { get; } = [];

    public Task<IReadOnlyList<ConfirmedAccount>> ListAfterAsync(
        Guid afterUserId, int limit, CancellationToken cancellationToken = default)
    {
        Calls.Add((afterUserId, limit));
        IReadOnlyList<ConfirmedAccount> page = _accounts
            .Where(a => a.UserId.CompareTo(afterUserId) > 0)
            .Take(limit)
            .ToList();
        return Task.FromResult(page);
    }
}

internal sealed class CapturingLogger<T> : Microsoft.Extensions.Logging.ILogger<T>
{
    public List<(Microsoft.Extensions.Logging.LogLevel Level, string Message)> Entries { get; } = [];

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

    public void Log<TState>(
        Microsoft.Extensions.Logging.LogLevel logLevel,
        Microsoft.Extensions.Logging.EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        var text = formatter(state, exception);
        if (state is IEnumerable<KeyValuePair<string, object?>> pairs)
            text += " " + string.Join(" ", pairs.Select(p => $"{p.Key}={p.Value}"));
        Entries.Add((logLevel, text));
    }

    public string All => string.Join("\n", Entries.Select(e => e.Message));
}
