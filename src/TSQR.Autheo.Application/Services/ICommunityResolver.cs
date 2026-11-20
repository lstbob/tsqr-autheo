namespace TSQR.Autheo.Application.Services;

/// <summary>
/// Resolves the community that owns an authenticated user. The tool library is
/// the source of truth for member-to-community membership; authentication
/// remains usable when the lookup is unavailable, but the token simply omits
/// the community claim.
/// </summary>
public interface ICommunityResolver
{
    Task<int?> ResolveCommunityIdAsync(Guid userId, CancellationToken ct = default);
}
