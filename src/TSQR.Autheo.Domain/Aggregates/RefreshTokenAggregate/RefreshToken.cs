using TSQR.Common.Errors;
using TSQR.Common.Results;

namespace TSQR.Autheo.Domain;

/// <summary>
/// Aggregate: a refresh token. Protects: rotation chain / family revocation
/// semantics — the same token may not be used twice; reuse revokes the chain.
/// </summary>
public sealed class RefreshToken : Entity<RefreshTokenId>, IAggregateRoot
{
    public UserId UserId { get; private set; }
    public string TokenHash { get; private set; } = string.Empty;
    public DateTime ExpiresAt { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public string CreatedByIp { get; private set; } = string.Empty;
    public DateTime? RevokedAt { get; private set; }
    public string? RevokedByIp { get; private set; }
    public string? ReplacedByTokenHash { get; private set; }
    public bool? RevokedReasonIsReuse { get; private set; }

    public bool IsActive => RevokedAt is null && ExpiresAt > DateTime.UtcNow;
    public bool IsExpired => ExpiresAt <= DateTime.UtcNow;

    private RefreshToken() { }

    public static Result<RefreshToken> Create(
        RefreshTokenId id,
        UserId userId,
        string tokenHash,
        DateTime expiresAt,
        string createdByIp)
    {
        if (string.IsNullOrWhiteSpace(tokenHash))
            return new ValidationError("TokenHash", "Token hash must be provided.");
        if (expiresAt == default)
            return new ValidationError("ExpiresAt", "Expiry time is required.");
        if (string.IsNullOrWhiteSpace(createdByIp))
            createdByIp = "unknown";

        return new RefreshToken
        {
            Id = id,
            UserId = userId,
            TokenHash = tokenHash,
            ExpiresAt = expiresAt,
            CreatedAt = DateTime.UtcNow,
            CreatedByIp = createdByIp,
        };
    }

    public Result<RefreshToken> Rotate(string newTokenHash, DateTime newExpiresAt, string? createdByIp)
    {
        if (!IsActive)
            return new ValidationError("RefreshToken", "Cannot rotate an inactive refresh token.");

        var createResult = Create(
            new RefreshTokenId(Guid.NewGuid()),
            UserId,
            newTokenHash,
            newExpiresAt,
            createdByIp ?? CreatedByIp);
        if (createResult.IsFailure)
            return createResult.Error;

        var replacement = createResult.Value;
        ReplacedByTokenHash = replacement.TokenHash;
        RevokedAt = DateTime.UtcNow;
        RevokedByIp = createdByIp ?? CreatedByIp;
        return replacement;
    }

    public void Revoke(string? byIp = null, bool reuseDetected = false)
    {
        // A token can be revoked once for a legitimate reason (rotation or
        // logout) and later offered again as a reuse signal. Preserve the
        // original audit fields in that case; only record why reuse was flagged.
        if (RevokedAt is not null)
        {
            if (reuseDetected)
                RevokedReasonIsReuse = true;
            return;
        }

        RevokedAt = DateTime.UtcNow;
        RevokedByIp = byIp ?? "unknown";
        RevokedReasonIsReuse = reuseDetected ? true : null;
    }

    /// <summary>
    /// Rehydrates an aggregate from persistence without re-running factory
    /// invariants. The persistence layer is the source of truth for already-
    /// persisted events; we must preserve <see cref="RevokedAt"/> /
    /// <see cref="ReplacedByTokenHash"/> exactly as stored.
    /// </summary>
    public static RefreshToken Rehydrate(
        RefreshTokenId id,
        UserId userId,
        string tokenHash,
        DateTime expiresAt,
        DateTime createdAt,
        string? createdByIp,
        DateTime? revokedAt,
        string? revokedByIp,
        string? replacedByTokenHash,
        bool? revokedReasonIsReuse)
        => new()
        {
            Id = id,
            UserId = userId,
            TokenHash = tokenHash,
            ExpiresAt = expiresAt,
            CreatedAt = createdAt,
            CreatedByIp = createdByIp ?? "unknown",
            RevokedAt = revokedAt,
            RevokedByIp = revokedByIp,
            ReplacedByTokenHash = replacedByTokenHash,
            RevokedReasonIsReuse = revokedReasonIsReuse,
        };
}
