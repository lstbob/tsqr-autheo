using TSQR.Autheo.Application.Commands;
using TSQR.Autheo.Domain;
using TSQR.Common.Errors;

namespace TSQR.Autheo.Tests;

public class ChangePasswordHandlerTests
{
    private readonly FakePasswordHasher _hasher = new();
    private readonly FakeUserRepository _users = new();
    private readonly FakeRefreshTokenRepository _refresh = new();
    private readonly FakeUnitOfWork _uow = new();

    private ChangePasswordHandler NewHandler() => new(_users, _refresh, _hasher, _uow);

    private User AddUser(string email)
    {
        var user = User.Create(
            new UserId(Guid.NewGuid()),
            email,
            _hasher.Hash("Current-Password-1"),
            "Test User",
            RoleName.Regular).Value;
        _users.Users.Add(user);
        return user;
    }

    private async Task AddTokenAsync(User user, string hash) =>
        await _refresh.AddAsync(RefreshToken.Create(
            new RefreshTokenId(Guid.NewGuid()),
            user.Id,
            hash,
            DateTime.UtcNow.AddDays(7),
            "127.0.0.1").Value);

    [Theory]
    [InlineData("Abcdefgh-12", "Password must be at least 12 characters.")]
    [InlineData("PASSWORD1234", "This password is too common. Choose a different password.")]
    public async Task Change_RejectsShortOrCommonNewPassword(string password, string message)
    {
        var user = AddUser("user@example.com");
        await AddTokenAsync(user, "u1");

        var result = await NewHandler().ExecuteAsync(
            new ChangePasswordCommand(user.Id.Value, "Current-Password-1", password));

        Assert.True(result.IsFailure);
        Assert.IsType<ValidationError>(result.Error);
        Assert.Equal(message, result.Error.Message);
        Assert.Equal(_hasher.Hash("Current-Password-1"), user.PasswordHash);
        Assert.Equal(0, _uow.SaveCount);
        Assert.Null(Assert.Single(_refresh.Snapshot()).RevokedAt);
    }

    [Fact]
    public async Task Change_Success_RevokesAllActiveRefreshTokensOfUser()
    {
        var user = AddUser("user@example.com");
        await AddTokenAsync(user, "u1");
        await AddTokenAsync(user, "u2");

        var result = await NewHandler().ExecuteAsync(
            new ChangePasswordCommand(user.Id.Value, "Current-Password-1", "Correct-Horse-42", "10.0.0.1"));

        Assert.True(result.IsSuccess);
        Assert.Equal(_hasher.Hash("Correct-Horse-42"), user.PasswordHash);
        Assert.Equal(1, _uow.SaveCount);
        Assert.All(_refresh.Snapshot(), t => Assert.NotNull(t.RevokedAt));
    }

    [Fact]
    public async Task Change_Success_LeavesOtherUsersTokensActive()
    {
        var user = AddUser("user@example.com");
        var other = AddUser("other@example.com");
        await AddTokenAsync(user, "u1");
        await AddTokenAsync(other, "o1");

        var result = await NewHandler().ExecuteAsync(
            new ChangePasswordCommand(user.Id.Value, "Current-Password-1", "Correct-Horse-42"));

        Assert.True(result.IsSuccess);
        var tokens = _refresh.Snapshot();
        Assert.NotNull(Assert.Single(tokens, t => t.TokenHash == "u1").RevokedAt);
        Assert.Null(Assert.Single(tokens, t => t.TokenHash == "o1").RevokedAt);
    }

    [Fact]
    public async Task Change_WrongCurrentPassword_RevokesNothing()
    {
        var user = AddUser("user@example.com");
        await AddTokenAsync(user, "u1");
        await AddTokenAsync(user, "u2");

        var result = await NewHandler().ExecuteAsync(
            new ChangePasswordCommand(user.Id.Value, "Wrong-Password-99", "Correct-Horse-42"));

        Assert.True(result.IsFailure);
        Assert.Equal(_hasher.Hash("Current-Password-1"), user.PasswordHash);
        Assert.Equal(0, _uow.SaveCount);
        Assert.All(_refresh.Snapshot(), t => Assert.Null(t.RevokedAt));
    }
}
