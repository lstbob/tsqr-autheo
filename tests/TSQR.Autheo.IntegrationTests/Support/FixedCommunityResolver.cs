using TSQR.Autheo.Application.Services;

namespace TSQR.Autheo.IntegrationTests;

public sealed class FixedCommunityResolver : ICommunityResolver
{
    public int? CommunityId { get; set; }

    public Task<int?> ResolveCommunityIdAsync(Guid userId, CancellationToken ct = default) =>
        Task.FromResult(CommunityId);
}
