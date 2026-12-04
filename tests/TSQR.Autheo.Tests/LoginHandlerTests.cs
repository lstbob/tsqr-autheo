using TSQR.Autheo.Application.Commands;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Domain;
using TSQR.Common.Errors;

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
            new InMemoryLoginAttemptTracker(new ManualTimeProvider()),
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
            new InMemoryLoginAttemptTracker(new ManualTimeProvider()),
            jwt,
            resolver,
            new FakeUnitOfWork());

        var result = await handler.ExecuteAsync(
            new LoginCommand(user.Email, "correct-password", "127.0.0.1"));

        Assert.True(result.IsSuccess);
        Assert.Null(jwt.LastCommunityId);
    }

    private static (LoginHandler Handler, FakeUserRepository Users, FakePasswordHasher Hasher) Build(User? user)
    {
        var hasher = new FakePasswordHasher();
        var users = new FakeUserRepository();
        if (user is not null)
            users.Users.Add(user);
        var handler = new LoginHandler(
            users,
            new FakeRefreshTokenRepository(),
            hasher,
            new InMemoryLoginAttemptTracker(new ManualTimeProvider()),
            new FakeJwtTokenService(),
            new FakeCommunityResolver(),
            new FakeUnitOfWork());
        return (handler, users, hasher);
    }

    private static User NewUser(string hash) =>
        User.Create(
            new UserId(Guid.NewGuid()),
            "member@example.com",
            hash,
            "Member User",
            RoleName.Regular).Value;

    [Fact]
    public async Task Login_UnknownEmail_VerifiesOnceAgainstDummyHash()
    {
        var (handler, _, hasher) = Build(null);

        var result = await handler.ExecuteAsync(
            new LoginCommand("nobody@example.com", "any-password-123", "127.0.0.1"));

        Assert.True(result.IsFailure);
        Assert.Equal("Invalid email or password.", result.Error.Message);
        Assert.Equal(new[] { hasher.DummyHash }, hasher.VerifiedHashes);
    }

    [Fact]
    public async Task Login_WrongPassword_VerifiesOnce()
    {
        var hasher = new FakePasswordHasher();
        var (handler, _, used) = Build(NewUser(hasher.Hash("correct-password")));

        var result = await handler.ExecuteAsync(
            new LoginCommand("member@example.com", "wrong-password", "127.0.0.1"));

        Assert.True(result.IsFailure);
        Assert.Single(used.VerifiedHashes);
    }

    [Fact]
    public async Task Login_InactiveUser_VerifiesOnceAndRejects()
    {
        var user = NewUser("hashed:correct-password");
        user.Deactivate();
        var (handler, _, hasher) = Build(user);

        var result = await handler.ExecuteAsync(
            new LoginCommand("member@example.com", "correct-password", "127.0.0.1"));

        Assert.True(result.IsFailure);
        var error = Assert.IsType<ValidationError>(result.Error);
        Assert.Equal("Credentials", error.Code);
        Assert.Equal("Invalid email or password.", error.Message);
        Assert.Single(hasher.VerifiedHashes);
    }

    [Fact]
    public async Task Login_LegacyHash_IsRehashed()
    {
        var user = NewUser(FakePasswordHasher.LegacyPrefix + "correct-password");
        var (handler, _, _) = Build(user);

        var result = await handler.ExecuteAsync(
            new LoginCommand("member@example.com", "correct-password", "127.0.0.1"));

        Assert.True(result.IsSuccess);
        Assert.Equal("hashed:correct-password", user.PasswordHash);
    }

    [Fact]
    public async Task Login_CurrentHash_IsNotRehashed()
    {
        var user = NewUser("hashed:correct-password");
        var (handler, _, _) = Build(user);

        var result = await handler.ExecuteAsync(
            new LoginCommand("member@example.com", "correct-password", "127.0.0.1"));

        Assert.True(result.IsSuccess);
        Assert.Equal("hashed:correct-password", user.PasswordHash);
    }
}
