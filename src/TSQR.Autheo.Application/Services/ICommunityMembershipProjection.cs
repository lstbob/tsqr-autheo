namespace TSQR.Autheo.Application.Services;

public interface ICommunityMembershipProjection
{
    Task ApplyJoinedAsync(Guid userId, int communityId, DateTime joinedAt, CancellationToken ct = default);

    Task ApplyLeftAsync(Guid userId, int communityId, DateTime leftAt, CancellationToken ct = default);
}
