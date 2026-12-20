namespace TSQR.Autheo.Application.Services;

/// <summary>
/// Resolves the community that owns an authenticated user from the local
/// community membership projection. A user without an active membership has no
/// community and the token omits the community claim.
/// </summary>
public interface ICommunityResolver
{
    Task<int?> ResolveCommunityIdAsync(Guid userId, CancellationToken ct = default);
}
