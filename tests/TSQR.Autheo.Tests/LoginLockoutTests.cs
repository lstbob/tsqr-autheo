using TSQR.Autheo.Application.Commands;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Domain;
using TSQR.Common.Errors;

namespace TSQR.Autheo.Tests;

public class LoginLockoutTests
{
    private const string Email = "member@example.com";
    private const string Password = "correct-password";

    private readonly ManualTimeProvider _time = new();
    private readonly FakePasswordHasher _hasher = new();
    private readonly FakeRefreshTokenRepository _refresh = new();
    private readonly FakeUserRepository _users = new();
    private readonly InMemoryLoginAttemptTracker _tracker;
    private readonly LoginHandler _handler;

    public LoginLockoutTests()
    {
        _tracker = new InMemoryLoginAttemptTracker(_time);
        _users.Users.Add(User.Create(
            new UserId(Guid.NewGuid()),
            Email,
            _hasher.Hash(Password),
            "Member User",
            RoleName.Regular).Value);
        _handler = new LoginHandler(
            _users,
            _refresh,
            _hasher,
            _tracker,
            new FakeJwtTokenService(),
            new FakeCommunityResolver(),
            new FakeUnitOfWork());
    }

    [Fact]
    public void Tracker_LocksAfterFiveFailuresInWindow()
    {
        for (var i = 0; i < 4; i++)
            _tracker.RecordFailure(Email);
        Assert.False(_tracker.IsLockedOut(Email));

        _tracker.RecordFailure(Email);

        Assert.True(_tracker.IsLockedOut(Email));
    }

    [Fact]
    public void Tracker_UnlocksAfterFifteenMinutes()
    {
        for (var i = 0; i < 5; i++)
            _tracker.RecordFailure(Email);
        _time.Advance(TimeSpan.FromMinutes(14));
        Assert.True(_tracker.IsLockedOut(Email));

        _time.Advance(TimeSpan.FromMinutes(1));

        Assert.False(_tracker.IsLockedOut(Email));
    }

    [Fact]
    public void Tracker_FailuresOutsideWindow_DoNotLock()
    {
        for (var i = 0; i < 4; i++)
            _tracker.RecordFailure(Email);
        _time.Advance(TimeSpan.FromMinutes(15));

        _tracker.RecordFailure(Email);

        Assert.False(_tracker.IsLockedOut(Email));
        for (var i = 0; i < 3; i++)
            _tracker.RecordFailure(Email);
        Assert.False(_tracker.IsLockedOut(Email));
        _tracker.RecordFailure(Email);
        Assert.True(_tracker.IsLockedOut(Email));
    }

    [Fact]
    public void Tracker_Reset_ClearsCount()
    {
        for (var i = 0; i < 4; i++)
            _tracker.RecordFailure(Email);
        _tracker.Reset(Email);

        for (var i = 0; i < 4; i++)
            _tracker.RecordFailure(Email);

        Assert.False(_tracker.IsLockedOut(Email));
    }

    [Fact]
    public void Tracker_KeyIgnoresCaseAndSpaces()
    {
        _tracker.RecordFailure("Member@Example.com");
        _tracker.RecordFailure(" member@example.com ");
        _tracker.RecordFailure("MEMBER@EXAMPLE.COM");
        _tracker.RecordFailure("member@example.com");
        _tracker.RecordFailure(" Member@example.com");

        Assert.True(_tracker.IsLockedOut("member@example.com"));
    }

    [Fact]
    public async Task Login_LockedEmail_RejectsCorrectPasswordWithAccountLocked_WithoutVerify()
    {
        await FailAsync(Email, 5);
        var verifiedBefore = _hasher.VerifiedHashes.Count;

        var result = await LoginAsync(Email, Password);

        Assert.True(result.IsFailure);
        var error = Assert.IsType<ValidationError>(result.Error);
        Assert.Equal("AccountLocked", error.Code);
        Assert.Equal(verifiedBefore, _hasher.VerifiedHashes.Count);
        Assert.Equal(0, _refresh.AddCount);
    }

    [Fact]
    public async Task Login_AfterLockoutEnds_CorrectPasswordSucceeds()
    {
        await FailAsync(Email, 5);
        _time.Advance(TimeSpan.FromMinutes(15));

        var result = await LoginAsync(Email, Password);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Login_Success_ResetsFailureCount()
    {
        await FailAsync(Email, 4);
        Assert.True((await LoginAsync(Email, Password)).IsSuccess);

        await FailAsync(Email, 4);

        Assert.False(_tracker.IsLockedOut(Email));
        Assert.True((await LoginAsync(Email, Password)).IsSuccess);
    }

    [Fact]
    public async Task Login_UnknownEmail_IsLockedTheSameWay()
    {
        await FailAsync("nobody@example.com", 5);

        Assert.True(_tracker.IsLockedOut("nobody@example.com"));
        var result = await LoginAsync("nobody@example.com", "any-password-123");
        var error = Assert.IsType<ValidationError>(result.Error);
        Assert.Equal("AccountLocked", error.Code);
    }

    private Task<TSQR.Common.Results.Result<AuthTokenResponse>> LoginAsync(string email, string password) =>
        _handler.ExecuteAsync(new LoginCommand(email, password, "127.0.0.1"));

    private async Task FailAsync(string email, int times)
    {
        for (var i = 0; i < times; i++)
            await LoginAsync(email, "wrong-password-value");
    }
}
