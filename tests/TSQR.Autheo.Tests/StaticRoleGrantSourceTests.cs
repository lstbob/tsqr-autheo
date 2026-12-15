using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Domain;
using TSQR.Common.Authorization;

namespace TSQR.Autheo.Tests;

public class StaticRoleGrantSourceTests
{
    [Theory]
    [InlineData(RoleName.Regular)]
    [InlineData(RoleName.LocationCoordinator)]
    [InlineData(RoleName.Admin)]
    public async Task ReturnsLegacyRoleAndRolePermissions(RoleName role)
    {
        var user = User.Create(
            new UserId(Guid.NewGuid()), "u@example.com", "hash", "U", role).Value;

        var result = await new StaticRoleGrantSource().ResolveAsync(user, 7);

        Assert.True(result.IsSuccess);
        Assert.Equal(user.Role.ToClaimValue(), result.Value.Role);
        Assert.Equal(
            RolePermissions.ForRole(user.Role.ToClaimValue()).OrderBy(p => p, StringComparer.Ordinal),
            result.Value.Permissions.OrderBy(p => p, StringComparer.Ordinal));
    }
}
