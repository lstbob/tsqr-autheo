using TSQR.Autheo.Application.Services;

namespace TSQR.Autheo.Infrastructure.Dapper.Repositories;

public sealed class CommunityMembershipStore(ISqlUnitOfWork uow)
    : ICommunityMembershipProjection, ICommunityResolver
{
    public async Task ApplyJoinedAsync(Guid userId, int communityId, DateTime joinedAt, CancellationToken ct = default)
    {
        await uow.Connection.ExecuteAsync(
            @"INSERT INTO community_memberships (user_id, community_id, joined_at, left_at)
              VALUES (@UserId, @CommunityId, @At, NULL)
              ON CONFLICT (user_id, community_id) DO UPDATE
              SET joined_at = EXCLUDED.joined_at, left_at = NULL
              WHERE GREATEST(community_memberships.joined_at, COALESCE(community_memberships.left_at, '-infinity'::timestamptz)) < EXCLUDED.joined_at",
            new { UserId = userId, CommunityId = communityId, At = joinedAt });
    }

    public async Task ApplyLeftAsync(Guid userId, int communityId, DateTime leftAt, CancellationToken ct = default)
    {
        await uow.Connection.ExecuteAsync(
            @"INSERT INTO community_memberships (user_id, community_id, joined_at, left_at)
              VALUES (@UserId, @CommunityId, @At, @At)
              ON CONFLICT (user_id, community_id) DO UPDATE
              SET left_at = EXCLUDED.left_at
              WHERE GREATEST(community_memberships.joined_at, COALESCE(community_memberships.left_at, '-infinity'::timestamptz)) <= EXCLUDED.left_at",
            new { UserId = userId, CommunityId = communityId, At = leftAt });
    }

    public async Task<int?> ResolveCommunityIdAsync(Guid userId, CancellationToken ct = default)
    {
        return await uow.Connection.QuerySingleOrDefaultAsync<int?>(
            @"SELECT community_id FROM community_memberships
              WHERE user_id = @UserId AND left_at IS NULL
              ORDER BY joined_at DESC, community_id DESC
              LIMIT 1",
            new { UserId = userId });
    }
}
