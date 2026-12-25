namespace TSQR.Autheo.Domain;

public interface IUserRepository
{
    Task<User?> GetByIdAsync(UserId id, CancellationToken cancellationToken = default);
    Task<User?> GetByEmailAsync(string email, CancellationToken cancellationToken = default);
    Task AddAsync(User user, CancellationToken cancellationToken = default);
    Task UpdateAsync(User user, CancellationToken cancellationToken = default);
    Task RecordLoginAsync(UserId id, DateTime at, CancellationToken cancellationToken = default);
    Task<bool> TryRehashPasswordAsync(UserId id, string expectedHash, string newHash, DateTime at, CancellationToken cancellationToken = default);
}

public interface IRefreshTokenRepository
{
    Task<RefreshToken?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<RefreshToken?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default);
    Task AddAsync(RefreshToken token, CancellationToken cancellationToken = default);

    /// <summary>
    /// Applies a rotation only if the persisted parent has not already been
    /// rotated or revoked. Returns false when another request won the race.
    /// </summary>
    Task<bool> TryUpdateRotationAsync(RefreshToken token, CancellationToken cancellationToken = default);

    /// <summary>
    /// Persists non-rotation state changes such as revocation/reuse markers.
    /// </summary>
    Task UpdateAsync(RefreshToken token, CancellationToken cancellationToken = default);

    Task<int> RevokeAllForUserAsync(UserId userId, string revokedByIp, CancellationToken cancellationToken = default);
}