using TSQR.Autheo.Application.Services;

namespace TSQR.Autheo.Tests;

public class AccessGrantsTests
{
    private static RoleGrant Grant(int? community, string role, params string[] permissions) =>
        new(community, role, permissions);

    [Fact]
    public void Compose_UnionsPermissionsOfActiveCommunityAndPlatformGrants()
    {
        var result = AccessGrants.Compose(
            [
                Grant(7, "Regular", "reservations.self_service"),
                Grant(null, "Admin", "platform.communities.manage"),
            ],
            7);

        Assert.Equal(
            ["platform.communities.manage", "reservations.self_service"],
            result.Permissions.OrderBy(p => p, StringComparer.Ordinal).ToArray());
        Assert.Equal("Admin", result.Role);
    }

    [Fact]
    public void Compose_IgnoresGrantsOfAnotherCommunity()
    {
        var result = AccessGrants.Compose([Grant(9, "LocationCoordinator", "tools.manage")], 7);

        Assert.DoesNotContain("tools.manage", result.Permissions);
        Assert.Equal("Regular", result.Role);
    }

    [Fact]
    public void Compose_DropsPlatformPermissionFromCommunityGrant()
    {
        var result = AccessGrants.Compose(
            [Grant(7, "LocationCoordinator", "platform.communities.manage", "tools.manage")],
            7);

        Assert.DoesNotContain("platform.communities.manage", result.Permissions);
        Assert.Contains("tools.manage", result.Permissions);
    }

    [Fact]
    public void Compose_KeepsPlatformPermissionFromPlatformGrant()
    {
        var result = AccessGrants.Compose([Grant(null, "Admin", "platform.communities.manage")], 7);

        Assert.Contains("platform.communities.manage", result.Permissions);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    public void Compose_WithoutActiveCommunity_UsesOnlyPlatformGrants(int? community)
    {
        var result = AccessGrants.Compose(
            [
                Grant(7, "LocationCoordinator", "tools.manage"),
                Grant(null, "Admin", "platform.communities.manage"),
            ],
            community);

        Assert.Equal(["platform.communities.manage"], result.Permissions);
        Assert.Equal("Admin", result.Role);
    }

    [Theory]
    [InlineData("Admin", "LocationCoordinator", "Repairman", "Regular", "Admin")]
    [InlineData("Regular", "Repairman", "LocationCoordinator", "Regular", "LocationCoordinator")]
    [InlineData("Regular", "Repairman", "Regular", "Regular", "Repairman")]
    public void Compose_RoleIsHighestRankedAcceptedRole(
        string a, string b, string c, string d, string expected)
    {
        var grants = new[] { a, b, c, d }.Select(r => Grant(7, r, $"p.{r}")).ToArray();

        Assert.Equal(expected, AccessGrants.Compose(grants, 7).Role);
    }

    [Fact]
    public void Compose_RoleIgnoresGrantOfAnotherCommunity()
    {
        var result = AccessGrants.Compose(
            [Grant(9, "Admin", "x.y"), Grant(7, "Repairman", "tools.repair")],
            7);

        Assert.Equal("Repairman", result.Role);
    }

    [Theory]
    [InlineData("admin")]
    [InlineData("Superuser")]
    [InlineData("")]
    public void Compose_NoKnownRole_RoleIsRegularAndNoPermissions(string role)
    {
        var result = AccessGrants.Compose([Grant(7, role)], 7);

        Assert.Equal("Regular", result.Role);
        Assert.Empty(result.Permissions);
    }

    [Fact]
    public void Compose_NoGrants_RoleIsRegularAndNoPermissions()
    {
        var result = AccessGrants.Compose([], 7);

        Assert.Equal("Regular", result.Role);
        Assert.Empty(result.Permissions);
    }

    [Fact]
    public void Compose_DeduplicatesAndDropsBlankPermissions()
    {
        var result = AccessGrants.Compose(
            [
                Grant(7, "Regular", "b.x", "a.x", "", "  "),
                Grant(null, "Regular", "a.x", "b.x"),
            ],
            7);

        Assert.Equal(["a.x", "b.x"], result.Permissions);
    }

    [Theory]
    [InlineData]
    [InlineData("", "  ")]
    [InlineData("platform.communities.manage")]
    [InlineData("Platform.Communities.Manage")]
    public void Compose_CommunityGrantWithoutAcceptedPermission_DoesNotSetRole(params string[] permissions)
    {
        var result = AccessGrants.Compose([Grant(7, "Admin", permissions)], 7);

        Assert.Equal("Regular", result.Role);
        Assert.Empty(result.Permissions);
    }

    [Fact]
    public void Compose_DropsPlatformPermissionFromCommunityGrantIgnoringCase()
    {
        var result = AccessGrants.Compose(
            [Grant(7, "LocationCoordinator", "PLATFORM.users.manage", "Platform.Communities.Manage", "tools.manage")],
            7);

        Assert.Equal(["tools.manage"], result.Permissions);
    }

    [Theory]
    [InlineData("tools.manage platform.users.manage")]
    [InlineData("tools.manage,platform.users.manage")]
    [InlineData("tools.manage;Platform.Users.Manage")]
    [InlineData(" tools.manage ; ; platform.users.manage ")]
    public void Compose_SplitsPermissionValuesBeforeTheyAreFiltered(string value)
    {
        var result = AccessGrants.Compose([Grant(7, "LocationCoordinator", value)], 7);

        Assert.Equal(["tools.manage"], result.Permissions);
        Assert.Equal("LocationCoordinator", result.Role);
    }

    [Fact]
    public void Compose_SplitsPermissionValuesOfPlatformGrant()
    {
        var result = AccessGrants.Compose([Grant(null, "Admin", "platform.users.manage, platform.communities.manage")], 7);

        Assert.Equal(["platform.communities.manage", "platform.users.manage"], result.Permissions);
    }
}
