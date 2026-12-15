using TSQR.Autheo.Domain;
using TSQR.Common.Authorization;
using TSQR.Common.Results;

namespace TSQR.Autheo.Application.Services;

public sealed class StaticRoleGrantSource : IRoleGrantSource
{
    public Task<Result<AccessGrants>> ResolveAsync(
        User user,
        int? communityId,
        CancellationToken ct = default)
    {
        var role = user.Role.ToClaimValue();
        return Task.FromResult<Result<AccessGrants>>(
            AccessGrants.FromLegacyRole(role, RolePermissions.ForRole(role)));
    }
}
