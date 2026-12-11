using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.Extensions.Options;
using TSQR.Autheo.Application.Commands;
using TSQR.Autheo.Application.Errors;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Domain;

namespace TSQR.Autheo.Tests;

public class TokenPermissionsFromGrantsTests
{
    private static JwtTokenService CreateService() =>
        new(Options.Create(new JwtOptions
        {
            Key = "test-key-at-least-32-characters-long!!",
            AllowSymmetricKey = true,
            Issuer = "tsqr-autheo",
            Audience = "tsqr-services",
            UserAudience = "tsqr-services",
            ExchangeSourceAudiences = "tsqr-services",
            AccessTokenExpirationMinutes = 15,
        }));

    private static User CreateUser(RoleName role = RoleName.Regular, string password = "hashed:pw") =>
        User.Create(new UserId(Guid.NewGuid()), "ana@example.com", password, "Ana", role).Value;

    private static JwtSecurityToken Read(string token) => new JwtSecurityTokenHandler().ReadJwtToken(token);

    private static string[] Permissions(JwtSecurityToken jwt) =>
        jwt.Claims.Where(c => c.Type == "permission").Select(c => c.Value).OrderBy(v => v, StringComparer.Ordinal).ToArray();

    private static RoleGrant Grant(int? community, string role, params string[] permissions) =>
        new(community, role, permissions);

    private sealed record Setup(
        LoginHandler Login,
        RefreshHandler Refresh,
        FakeRoleGrantSource Grants,
        FakeCommunityResolver Community,
        FakeRefreshTokenRepository RefreshRepo,
        User User);

    private static Setup CreateHandlers()
    {
        var hasher = new FakePasswordHasher();
        var user = CreateUser(password: hasher.Hash("pw"));
        var userRepo = new FakeUserRepository();
        userRepo.Users.Add(user);
        var refreshRepo = new FakeRefreshTokenRepository();
        var grants = new FakeRoleGrantSource();
        var community = new FakeCommunityResolver { CommunityId = 7 };
        var jwt = CreateService();
        var uow = new FakeUnitOfWork();
        var login = new LoginHandler(
            userRepo, refreshRepo, hasher, jwt, community, grants,
            new InMemoryLoginAttemptTracker(new AccountLockoutOptions(), TimeProvider.System), uow);
        var refresh = new RefreshHandler(userRepo, refreshRepo, jwt, community, grants, uow);
        return new Setup(login, refresh, grants, community, refreshRepo, user);
    }

    [Fact]
    public void IssueAccessToken_PermissionClaimsEqualGrantPermissions()
    {
        var user = CreateUser(RoleName.Admin);
        var grants = AccessGrants.Compose([Grant(7, "Regular", "a.one", "b.two")], 7);

        var (token, _, _) = CreateService().IssueAccessToken(user, 7, grants, "127.0.0.1");

        Assert.Equal(["a.one", "b.two"], Permissions(Read(token)));
    }

    [Fact]
    public void IssueAccessToken_RoleClaimFromGrants()
    {
        var user = CreateUser(RoleName.Admin);
        var grants = AccessGrants.Compose([Grant(7, "Repairman", "tools.repair")], 7);

        var (token, _, _) = CreateService().IssueAccessToken(user, 7, grants, "127.0.0.1");

        var jwt = Read(token);
        Assert.Contains(jwt.Claims, c => c.Type == ClaimTypes.Role && c.Value == "Repairman");
        Assert.Contains(jwt.Claims, c => c.Type == "role" && c.Value == "Repairman");
        Assert.DoesNotContain(jwt.Claims, c => c.Type == "role" && c.Value == "Admin");
    }

    [Fact]
    public async Task TwoCommunities_DifferentRolesGiveDifferentClaims()
    {
        var s = CreateHandlers();
        s.Grants.Grants.Add(Grant(7, "LocationCoordinator", "tools.manage"));
        s.Grants.Grants.Add(Grant(8, "Regular", "reservations.self_service"));

        s.Community.CommunityId = 7;
        var first = (await s.Login.ExecuteAsync(new LoginCommand("ana@example.com", "pw", "ip"))).Value;
        s.Community.CommunityId = 8;
        var second = (await s.Login.ExecuteAsync(new LoginCommand("ana@example.com", "pw", "ip"))).Value;

        var jwt7 = Read(first.AccessToken);
        var jwt8 = Read(second.AccessToken);
        Assert.Equal(["tools.manage"], Permissions(jwt7));
        Assert.Equal(["reservations.self_service"], Permissions(jwt8));
        Assert.Equal("LocationCoordinator", jwt7.Claims.Single(c => c.Type == "role").Value);
        Assert.Equal("Regular", jwt8.Claims.Single(c => c.Type == "role").Value);
        Assert.Equal("LocationCoordinator", first.User.Role);
        Assert.Equal("Regular", second.User.Role);
    }

    [Fact]
    public async Task Login_GrantSourceFails_ReturnsDependencyUnavailableAndStoresNoRefreshToken()
    {
        var s = CreateHandlers();
        s.Grants.Fail = true;

        var result = await s.Login.ExecuteAsync(new LoginCommand("ana@example.com", "pw", "ip"));

        Assert.True(result.IsFailure);
        var error = Assert.IsType<DependencyUnavailableError>(result.Error);
        Assert.Equal("identity_unavailable", error.Code);
        Assert.Equal(0, s.RefreshRepo.AddCount);
        Assert.Empty(s.RefreshRepo.Snapshot());
    }

    [Fact]
    public async Task Login_PassesResolvedCommunityToGrantSource()
    {
        var s = CreateHandlers();
        s.Community.CommunityId = 7;

        await s.Login.ExecuteAsync(new LoginCommand("ana@example.com", "pw", "ip"));
        s.Community.CommunityId = null;
        await s.Login.ExecuteAsync(new LoginCommand("ana@example.com", "pw", "ip"));

        Assert.Equal(2, s.Grants.Calls.Count);
        Assert.Equal((s.User.Id.Value.ToString(), (int?)7), s.Grants.Calls[0]);
        Assert.Null(s.Grants.Calls[1].CommunityId);
    }

    [Fact]
    public async Task Login_UserInfoRoleMatchesRoleClaim()
    {
        var s = CreateHandlers();
        s.Grants.Grants.Add(Grant(7, "Repairman", "tools.repair"));

        var response = (await s.Login.ExecuteAsync(new LoginCommand("ana@example.com", "pw", "ip"))).Value;

        var roleClaim = Read(response.AccessToken).Claims.Single(c => c.Type == "role").Value;
        Assert.Equal("Repairman", roleClaim);
        Assert.Equal(roleClaim, response.User.Role);
    }

    [Fact]
    public async Task Refresh_GrantSourceFails_ReturnsDependencyUnavailableAndKeepsRefreshTokenActive()
    {
        var s = CreateHandlers();
        var login = (await s.Login.ExecuteAsync(new LoginCommand("ana@example.com", "pw", "ip"))).Value;
        s.Grants.Fail = true;

        var result = await s.Refresh.ExecuteAsync(new RefreshCommand(login.RefreshToken, "ip"));

        Assert.True(result.IsFailure);
        Assert.Equal("identity_unavailable", Assert.IsType<DependencyUnavailableError>(result.Error).Code);
        var stored = Assert.Single(s.RefreshRepo.Snapshot());
        Assert.True(stored.IsActive);
        Assert.Null(stored.ReplacedByTokenHash);

        s.Grants.Fail = false;
        var retry = await s.Refresh.ExecuteAsync(new RefreshCommand(login.RefreshToken, "ip"));
        Assert.True(retry.IsSuccess);
    }

    [Fact]
    public async Task Refresh_AfterPermissionRemoved_NextTokenLacksPermission()
    {
        var s = CreateHandlers();
        s.Grants.Grants.Add(Grant(7, "LocationCoordinator", "tools.manage", "reservations.self_service"));
        var login = (await s.Login.ExecuteAsync(new LoginCommand("ana@example.com", "pw", "ip"))).Value;
        Assert.Contains("tools.manage", Permissions(Read(login.AccessToken)));

        s.Grants.Grants.Clear();
        s.Grants.Grants.Add(Grant(7, "LocationCoordinator", "reservations.self_service"));
        var refreshed = (await s.Refresh.ExecuteAsync(new RefreshCommand(login.RefreshToken, "ip"))).Value;

        Assert.DoesNotContain("tools.manage", Permissions(Read(refreshed.AccessToken)));
        Assert.Contains("reservations.self_service", Permissions(Read(refreshed.AccessToken)));
    }
}
