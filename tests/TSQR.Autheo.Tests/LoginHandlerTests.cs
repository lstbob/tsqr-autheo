using TSQR.Autheo.Application.Commands;
using TSQR.Autheo.Application.Services;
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
            new StaticRoleGrantSource(),
            new InMemoryLoginAttemptTracker(new AccountLockoutOptions(), TimeProvider.System),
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
            new StaticRoleGrantSource(),
            new InMemoryLoginAttemptTracker(new AccountLockoutOptions(), TimeProvider.System),
            new FakeUnitOfWork());

        var result = await handler.ExecuteAsync(
            new LoginCommand(user.Email, "correct-password", "127.0.0.1"));

        Assert.True(result.IsSuccess);
        Assert.Null(jwt.LastCommunityId);
    }

    private const string Correct = "Correct-Horse-42";
    private const string Invalid = "Invalid email or password.";
    private const string Locked = "Too many failed sign-in attempts. Try again later.";

    private readonly FakePasswordHasher _hasher = new();
    private readonly FakeUserRepository _users = new();
    private readonly FakeRefreshTokenRepository _refresh = new();
    private readonly FakeJwtTokenService _jwt = new();
    private readonly ManualTimeProvider _time = new();

    private LoginHandler NewHandler() =>
        new(
            _users,
            _refresh,
            _hasher,
            _jwt,
            new FakeCommunityResolver(),
            new StaticRoleGrantSource(),
            new InMemoryLoginAttemptTracker(new AccountLockoutOptions(), _time),
            new FakeUnitOfWork());

    [Fact]
    public async Task Login_UnconfirmedUser_IsRejectedWithTheWorkOfAnUnknownEmail()
    {
        var user = User.Create(
            new UserId(Guid.NewGuid()),
            "new@example.com",
            _hasher.Hash(Correct),
            "New User",
            RoleName.Regular,
            isEmailConfirmed: false).Value;
        _users.Users.Add(user);

        var result = await NewHandler().ExecuteAsync(new LoginCommand(user.Email, Correct, "127.0.0.1"));

        Assert.True(result.IsFailure);
        Assert.Equal(Invalid, result.Error.Message);
        Assert.Equal(_hasher.DummyHash, Assert.Single(_hasher.VerifiedHashes));
        Assert.Equal(0, _refresh.AddCount);
    }

    private LoginHandler? _handler;
    private LoginHandler Handler => _handler ??= NewHandler();

    private User AddUser(string storedHash, bool active = true, string email = "member@example.com")
    {
        var user = User.Create(
            new UserId(Guid.NewGuid()),
            email,
            storedHash,
            "Member User",
            RoleName.Regular).Value;
        if (!active)
            user.Deactivate();
        _users.Users.Add(user);
        return user;
    }

    private Task<TSQR.Common.Results.Result<AuthTokenResponse>> LoginAsync(string email, string password) =>
        Handler.ExecuteAsync(new LoginCommand(email, password, "127.0.0.1"));

    private async Task FailAsync(string email, int times)
    {
        for (var i = 0; i < times; i++)
        {
            var result = await LoginAsync(email, "Wrong-Password-99");
            Assert.True(result.IsFailure);
        }
    }

    [Fact]
    public async Task Login_WithLegacyHash_RehashesAndSaves()
    {
        var user = AddUser(FakePasswordHasher.LegacyPrefix + Correct);

        var result = await LoginAsync(user.Email, Correct);

        Assert.True(result.IsSuccess);
        Assert.Equal(_hasher.Hash(Correct), user.PasswordHash);
        Assert.False(_hasher.NeedsRehash(user.PasswordHash));
        Assert.True(_hasher.Verify(Correct, user.PasswordHash));
    }

    [Fact]
    public async Task Login_WithCurrentHash_DoesNotRehash()
    {
        var current = _hasher.Hash(Correct);
        var user = AddUser(current);

        var result = await LoginAsync(user.Email, Correct);

        Assert.True(result.IsSuccess);
        Assert.Equal(current, user.PasswordHash);
    }

    [Fact]
    public async Task Login_WrongPassword_DoesNotRehash()
    {
        var legacy = FakePasswordHasher.LegacyPrefix + Correct;
        var user = AddUser(legacy);

        var result = await LoginAsync(user.Email, "Wrong-Password-99");

        Assert.True(result.IsFailure);
        Assert.Equal(legacy, user.PasswordHash);
    }

    [Fact]
    public async Task Login_FiveFailures_LocksEmail()
    {
        var user = AddUser(_hasher.Hash(Correct));

        await FailAsync(user.Email, 5);
        var result = await LoginAsync(user.Email, Correct);

        Assert.True(result.IsFailure);
        Assert.Equal(Locked, result.Error.Message);
    }

    [Fact]
    public async Task Login_FourFailures_DoNotLock()
    {
        var user = AddUser(_hasher.Hash(Correct));

        await FailAsync(user.Email, 4);
        var result = await LoginAsync(user.Email, Correct);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Login_WhileLocked_RejectsCorrectPasswordAndIssuesNoTokens()
    {
        var user = AddUser(_hasher.Hash(Correct));
        await FailAsync(user.Email, 5);
        var verifiesBefore = _hasher.VerifyCalls;

        var result = await LoginAsync(user.Email, Correct);

        Assert.True(result.IsFailure);
        Assert.Equal(Locked, result.Error.Message);
        Assert.Equal(0, _refresh.AddCount);
        Assert.Equal(verifiesBefore, _hasher.VerifyCalls);
    }

    [Fact]
    public async Task Login_FailuresOutsideWindow_DoNotLock()
    {
        var user = AddUser(_hasher.Hash(Correct));
        await FailAsync(user.Email, 4);
        _time.Advance(TimeSpan.FromMinutes(16));
        await FailAsync(user.Email, 1);

        var result = await LoginAsync(user.Email, Correct);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Login_AfterLockoutExpires_AcceptsCorrectPassword()
    {
        var user = AddUser(_hasher.Hash(Correct));
        await FailAsync(user.Email, 5);
        _time.Advance(TimeSpan.FromMinutes(15));

        var result = await LoginAsync(user.Email, Correct);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Login_Success_ResetsFailureCount()
    {
        var user = AddUser(_hasher.Hash(Correct));
        await FailAsync(user.Email, 4);
        Assert.True((await LoginAsync(user.Email, Correct)).IsSuccess);
        await FailAsync(user.Email, 4);

        var result = await LoginAsync(user.Email, Correct);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Login_UnknownEmail_IsLockedTheSameWay()
    {
        const string email = "nobody@example.com";

        await FailAsync(email, 5);
        var result = await LoginAsync(email, Correct);

        Assert.True(result.IsFailure);
        Assert.Equal(Locked, result.Error.Message);
    }

    [Fact]
    public async Task Login_UnknownEmail_VerifiesOnceAgainstDummyHash()
    {
        var result = await LoginAsync("nobody@example.com", Correct);

        Assert.True(result.IsFailure);
        Assert.Equal(Invalid, result.Error.Message);
        Assert.Equal(new[] { _hasher.DummyHash }, _hasher.VerifiedHashes);
    }

    [Fact]
    public async Task Login_InactiveUser_VerifiesOnceAgainstStoredHash()
    {
        var stored = _hasher.Hash(Correct);
        var user = AddUser(stored, active: false);

        var result = await LoginAsync(user.Email, Correct);

        Assert.True(result.IsFailure);
        Assert.Equal(Invalid, result.Error.Message);
        Assert.Equal(new[] { stored }, _hasher.VerifiedHashes);
    }

    [Fact]
    public async Task Login_WrongPassword_VerifiesOnceAgainstStoredHash()
    {
        var stored = _hasher.Hash(Correct);
        var user = AddUser(stored);

        var result = await LoginAsync(user.Email, "Wrong-Password-99");

        Assert.True(result.IsFailure);
        Assert.Equal(Invalid, result.Error.Message);
        Assert.Equal(new[] { stored }, _hasher.VerifiedHashes);
    }

    [Fact]
    public async Task Login_UnknownInactiveAndWrongPassword_ReturnIdenticalError()
    {
        var active = AddUser(_hasher.Hash(Correct), email: "active@example.com");
        var inactive = AddUser(_hasher.Hash(Correct), active: false, email: "inactive@example.com");

        var unknown = await LoginAsync("nobody@example.com", Correct);
        var inactiveResult = await LoginAsync(inactive.Email, Correct);
        var wrong = await LoginAsync(active.Email, "Wrong-Password-99");

        foreach (var result in new[] { inactiveResult, wrong })
        {
            Assert.True(result.IsFailure);
            Assert.Equal(unknown.Error.GetType(), result.Error.GetType());
            Assert.Equal(unknown.Error.Code, result.Error.Code);
            Assert.Equal(Invalid, result.Error.Message);
        }

        Assert.Equal(Invalid, unknown.Error.Message);
    }

    [Fact]
    public async Task A_successful_sign_in_stores_only_the_sign_in_time_and_ignores_the_row_version()
    {
        var user = AddUser(_hasher.Hash(Correct));
        _users.ReadCopies = true;
        _users.AfterRead = stored => _users.ChangeFullName(stored.Id, "Changed Elsewhere");

        var result = await LoginAsync(user.Email, Correct);

        Assert.True(result.IsSuccess);
        var call = Assert.Single(_users.RecordLoginCalls);
        Assert.Equal(user.Id.Value, call.Id.Value);
        Assert.NotNull(_users.Users.Single().LastLoginAt);
        Assert.Equal(0, _users.UpdateCount);
        Assert.Empty(_users.RehashCalls);
    }

    [Fact]
    public async Task A_successful_sign_in_keeps_a_change_that_another_request_made_to_the_user()
    {
        var user = AddUser(_hasher.Hash(Correct));
        _users.ReadCopies = true;
        _users.AfterRead = stored => _users.ChangeFullName(stored.Id, "Changed Elsewhere");

        var result = await LoginAsync(user.Email, Correct);

        Assert.True(result.IsSuccess);
        var stored = _users.Users.Single();
        Assert.Equal("Changed Elsewhere", stored.FullName);
        Assert.NotNull(stored.LastLoginAt);
        Assert.Equal(0, _users.UpdateCount);
    }

    [Fact]
    public async Task A_password_rehash_does_not_overwrite_a_newer_password()
    {
        var user = AddUser(FakePasswordHasher.LegacyPrefix + Correct);
        const string newer = "hashed:Newer-Password-77";
        _users.ReadCopies = true;
        _users.AfterRead = stored => stored.ChangePassword(newer);

        var result = await LoginAsync(user.Email, Correct);

        Assert.True(result.IsSuccess);
        var call = Assert.Single(_users.RehashCalls);
        Assert.Equal(FakePasswordHasher.LegacyPrefix + Correct, call.ExpectedHash);
        Assert.Equal(newer, user.PasswordHash);
        Assert.Equal(0, _users.UpdateCount);
    }

    [Fact]
    public async Task A_rehash_goes_through_the_compare_and_set_and_stores_the_new_hash()
    {
        var legacy = FakePasswordHasher.LegacyPrefix + Correct;
        var user = AddUser(legacy);

        var result = await LoginAsync(user.Email, Correct);

        Assert.True(result.IsSuccess);
        var call = Assert.Single(_users.RehashCalls);
        Assert.Equal(legacy, call.ExpectedHash);
        Assert.Equal(_hasher.Hash(Correct), call.NewHash);
        Assert.Equal(_hasher.Hash(Correct), user.PasswordHash);
        Assert.Single(_users.RecordLoginCalls);
        Assert.Equal(0, _users.UpdateCount);
    }

    [Fact]
    public async Task Failed_sign_ins_still_lock_the_account()
    {
        var user = AddUser(_hasher.Hash(Correct));

        await FailAsync(user.Email, 5);
        var result = await LoginAsync(user.Email, Correct);

        Assert.True(result.IsFailure);
        Assert.Equal(Locked, result.Error.Message);
        Assert.Empty(_users.RecordLoginCalls);
        Assert.Equal(0, _users.UpdateCount);
    }
}
