using TSQR.Autheo.Application.Commands;
using TSQR.Autheo.Domain;

namespace TSQR.Autheo.Tests;

public class LoginHandlerTests
{
    [Fact]
    public async Task Login_PassesResolvedCommunityToTokenIssuer()
    {
        var hasher = new FakePasswordHasher();
        var user = User.Create(
            new UserId(Guid.NewGuid()),
            "member@example.com",
            hasher.Hash("correct-password"),
            "Member User",
            RoleName.Regular).Value;

        var userRepo = new FakeUserRepository();
        userRepo.Users.Add(user);
        var jwt = new FakeJwtTokenService();
        var resolver = new FakeCommunityResolver { CommunityId = 7 };
        var handler = new LoginHandler(
            userRepo,
            new FakeRefreshTokenRepository(),
            hasher,
            jwt,
            resolver,
            new FakeUnitOfWork());

        var result = await handler.ExecuteAsync(
            new LoginCommand(user.Email, "correct-password", "127.0.0.1"));

        Assert.True(result.IsSuccess);
        Assert.Equal(7, jwt.LastCommunityId);
        Assert.Equal(user.Id.Value, Assert.Single(resolver.RequestedUserIds));
    }

    [Fact]
    public async Task Login_WithoutLinkedMember_IssuesTokenWithoutCommunity()
    {
        var hasher = new FakePasswordHasher();
        var user = User.Create(
            new UserId(Guid.NewGuid()),
            "unlinked@example.com",
            hasher.Hash("correct-password"),
            "Unlinked User",
            RoleName.Regular).Value;

        var userRepo = new FakeUserRepository();
        userRepo.Users.Add(user);
        var jwt = new FakeJwtTokenService();
        var resolver = new FakeCommunityResolver { CommunityId = null };
        var handler = new LoginHandler(
            userRepo,
            new FakeRefreshTokenRepository(),
            hasher,
            jwt,
            resolver,
            new FakeUnitOfWork());

        var result = await handler.ExecuteAsync(
            new LoginCommand(user.Email, "correct-password", "127.0.0.1"));

        Assert.True(result.IsSuccess);
        Assert.Null(jwt.LastCommunityId);
    }
}
