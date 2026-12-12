using TSQR.Autheo.Application.Commands;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Domain;

namespace TSQR.Autheo.Tests;

public class RefreshRotationTests
{
    [Fact]
    public async Task ConcurrentRefresh_CreatesOneReplacementAndRevokesTheFamily()
    {
        var user = User.Create(
            new UserId(Guid.NewGuid()),
            "user@example.com",
            "password-hash",
            "Test User",
            RoleName.Regular).Value;

        var userRepo = new FakeUserRepository();
        userRepo.Users.Add(user);

        var refreshRepo = new FakeRefreshTokenRepository();
        var parent = RefreshToken.Create(
            new RefreshTokenId(Guid.NewGuid()),
            user.Id,
            RefreshHandler.HashToken("parent-raw"),
            DateTime.UtcNow.AddDays(7),
            "setup").Value;
        await refreshRepo.AddAsync(parent);

        refreshRepo.InitialReadGate = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var handler = new RefreshHandler(
            userRepo,
            refreshRepo,
            new FakeJwtTokenService(),
            new FakeCommunityResolver { CommunityId = 1 },
            new StaticRoleGrantSource(),
            new FakeUnitOfWork());

        var results = await Task.WhenAll(
            handler.ExecuteAsync(new RefreshCommand("parent-raw", "client-a")),
            handler.ExecuteAsync(new RefreshCommand("parent-raw", "client-b")));

        Assert.Equal(1, results.Count(r => r.IsSuccess));
        Assert.Equal(1, results.Count(r => r.IsFailure));

        var tokens = refreshRepo.Snapshot();
        Assert.Equal(2, tokens.Count);

        var storedParent = tokens.Single(t => t.Id.Value == parent.Id.Value);
        var child = tokens.Single(t => t.Id.Value != parent.Id.Value);

        Assert.Equal(child.TokenHash, storedParent.ReplacedByTokenHash);
        Assert.NotNull(storedParent.RevokedAt);
        Assert.True(storedParent.RevokedReasonIsReuse);

        Assert.NotNull(child.RevokedAt);
        Assert.True(child.RevokedReasonIsReuse);
    }
}
