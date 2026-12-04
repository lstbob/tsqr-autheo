using TSQR.Autheo.Application.Commands;
using TSQR.Autheo.Domain;
using TSQR.Common.Errors;

namespace TSQR.Autheo.Tests;

public class ChangePasswordTests
{
    private const string Current = "Current-Passw0rd-1";
    private const string Next = "Next-Passw0rd-123";

    private readonly FakePasswordHasher _hasher = new();
    private readonly FakeUserRepository _users = new();
    private readonly FakeRefreshTokenRepository _refresh = new();
    private readonly FakeUnitOfWork _uow = new();
    private readonly User _user;
    private readonly User _other;

    public ChangePasswordTests()
    {
        _user = NewUser("user@example.com");
        _other = NewUser("other@example.com");
        _users.Users.Add(_user);
        _users.Users.Add(_other);
    }

    private ChangePasswordHandler Handler() => new(_users, _refresh, _hasher, _uow);

    [Fact]
    public async Task ChangePassword_Success_RevokesAllRefreshTokensOfUserOnly()
    {
        await AddRefreshAsync(_user, "a1");
        await AddRefreshAsync(_user, "a2");
        await AddRefreshAsync(_other, "b1");

        var result = await Handler().ExecuteAsync(
            new ChangePasswordCommand(_user.Id.Value, Current, Next, "127.0.0.1"));

        Assert.True(result.IsSuccess);
        var tokens = _refresh.Snapshot();
        Assert.All(tokens.Where(t => t.UserId.Value == _user.Id.Value), t => Assert.NotNull(t.RevokedAt));
        Assert.Null(Assert.Single(tokens, t => t.UserId.Value == _other.Id.Value).RevokedAt);
        Assert.Equal(_hasher.Hash(Next), _user.PasswordHash);
        Assert.Equal(1, _uow.SaveCount);
    }

    [Fact]
    public async Task ChangePassword_WrongCurrentPassword_RevokesNothing()
    {
        await AddRefreshAsync(_user, "a1");

        var result = await Handler().ExecuteAsync(
            new ChangePasswordCommand(_user.Id.Value, "Wrong-Passw0rd-1", Next, "127.0.0.1"));

        Assert.True(result.IsFailure);
        var error = Assert.IsType<ValidationError>(result.Error);
        Assert.Equal("Current password is incorrect.", error.Message);
        Assert.Null(Assert.Single(_refresh.Snapshot()).RevokedAt);
        Assert.Equal(0, _uow.SaveCount);
    }

    [Fact]
    public async Task ChangePassword_ShortNewPassword_ReturnsValidation()
    {
        await AddRefreshAsync(_user, "a1");

        var result = await Handler().ExecuteAsync(
            new ChangePasswordCommand(_user.Id.Value, Current, new string('a', 11)));

        Assert.True(result.IsFailure);
        var error = Assert.IsType<ValidationError>(result.Error);
        Assert.Equal("NewPassword", error.Code);
        Assert.Null(Assert.Single(_refresh.Snapshot()).RevokedAt);
        Assert.Equal(0, _uow.SaveCount);
    }

    private Task AddRefreshAsync(User user, string hash) =>
        _refresh.AddAsync(RefreshToken.Create(
            new RefreshTokenId(Guid.NewGuid()),
            user.Id,
            hash,
            DateTime.UtcNow.AddDays(7),
            "127.0.0.1").Value);

    private User NewUser(string email) =>
        User.Create(
            new UserId(Guid.NewGuid()),
            email,
            _hasher.Hash(Current),
            "Test User",
            RoleName.Regular).Value;
}
