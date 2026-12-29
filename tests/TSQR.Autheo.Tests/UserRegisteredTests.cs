using TSQR.Autheo.Application.Commands;
using TSQR.Autheo.Application.IntegrationEvents;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Domain;

namespace TSQR.Autheo.Tests;

public class UserRegisteredTests
{
    private const string Password = "dummy-Passw0rd";
    private const string Email = "ada@example.org";
    private const string Name = "Ada Lovelace";

    private readonly FakeUserRepository _users = new();
    private readonly FakePasswordResetTokenRepository _tokens = new();
    private readonly FakeEmailSender _sender = new();
    private readonly FakeUnitOfWork _uow = new();
    private readonly FakePasswordHasher _hasher = new();
    private readonly ManualTimeProvider _time = new();
    private readonly CapturingLogger<UserRegisteredHandler> _log = new();
    private readonly Guid _u1 = Guid.NewGuid();

    public UserRegisteredTests()
    {
        _time.Advance(new DateTime(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc) - _time.GetUtcNow().UtcDateTime);
    }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    private UserRegisteredHandler NewHandler() =>
        new(_users, new AccountEmails(_tokens, _sender, _uow), _time, _log);

    private static UserRegistered Event(Guid userId, string email, string name, DateTime occurredOn, Guid? eventId = null) =>
        new()
        {
            EventId = eventId ?? Guid.NewGuid(),
            OccurredOn = occurredOn,
            UserId = userId,
            Email = email,
            FullName = name,
        };

    private Task Handle(Guid userId, string email, string name, TimeSpan age, Guid? eventId = null) =>
        NewHandler().HandleAsync(Event(userId, email, name, Now - age, eventId), CancellationToken.None);

    private Task HandleDefault(TimeSpan age) => Handle(_u1, Email, Name, age);

    private User Confirmed(Guid id, string email)
    {
        var user = User.Rehydrate(
            new UserId(id), email, _hasher.Hash(Password), "Other User", RoleName.Regular,
            true, true, Now.AddDays(-30), Now.AddDays(-30), null);
        _users.Users.Add(user);
        return user;
    }

    private User Unconfirmed(Guid id, string email, TimeSpan age)
    {
        var created = Now - age;
        var user = User.Rehydrate(
            new UserId(id), email, "!", "Unconfirmed User", RoleName.Regular,
            true, false, created, created, null);
        _users.Users.Add(user);
        return user;
    }

    private int AccountsOf(Guid id) => _users.Users.Count(u => u.Id.Value == id);

    private int OpenLinksOf(Guid id) => _tokens.Tokens.Count(t => t.UserId == id && !t.IsUsed);

    private LoginHandler NewLogin() =>
        new(
            _users,
            new FakeRefreshTokenRepository(),
            _hasher,
            new FakeJwtTokenService(),
            new FakeCommunityResolver(),
            new StaticRoleGrantSource(),
            new InMemoryLoginAttemptTracker(new AccountLockoutOptions(), TimeProvider.System),
            new FakeUnitOfWork());

    private static void AssertNoPersonalData(string logs)
    {
        Assert.DoesNotContain("ada@example.org", logs, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Ada", logs);
        Assert.DoesNotContain("Lovelace", logs);
    }

    [Fact]
    public async Task A_new_registration_creates_an_unconfirmed_account_without_a_usable_password()
    {
        await Handle(_u1, "  Ada@Example.org ", "  Ada Lovelace  ", TimeSpan.FromHours(1));

        var user = Assert.Single(_users.Users);
        Assert.Equal(_u1, user.Id.Value);
        Assert.Equal("ada@example.org", user.Email);
        Assert.Equal("Ada Lovelace", user.FullName);
        Assert.Equal(RoleName.Regular, user.Role);
        Assert.False(user.IsEmailConfirmed);
        var login = await NewLogin().ExecuteAsync(new LoginCommand("ada@example.org", Password, "127.0.0.1"));
        Assert.True(login.IsFailure);
    }

    [Fact]
    public async Task The_link_expires_24_hours_after_the_registration_in_identity()
    {
        await HandleDefault(TimeSpan.FromHours(2));

        var sent = Assert.Single(_sender.RegistrationLinks);
        Assert.Equal(Email, sent.Email);
        Assert.Equal(new DateTime(2026, 12, 30, 10, 0, 0, DateTimeKind.Utc), sent.ExpiresAt);
        var stored = Assert.Single(_tokens.Tokens);
        Assert.Equal(PasswordResetTokenSecret.Hash(sent.Token), stored.TokenHash);
        Assert.Equal(sent.ExpiresAt, stored.ExpiresAt);
    }

    [Fact]
    public async Task A_late_delivery_does_not_extend_the_link()
    {
        await HandleDefault(TimeSpan.FromHours(23) + TimeSpan.FromMinutes(59));

        var sent = Assert.Single(_sender.RegistrationLinks);
        Assert.Equal(Email, sent.Email);
        Assert.Equal(new DateTime(2026, 12, 29, 12, 1, 0, DateTimeKind.Utc), sent.ExpiresAt);
    }

    [Fact]
    public async Task An_event_with_a_time_in_the_future_does_not_give_a_longer_link()
    {
        await HandleDefault(TimeSpan.FromMinutes(-10));

        var sent = Assert.Single(_sender.RegistrationLinks);
        Assert.Equal(new DateTime(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc), sent.ExpiresAt);
    }

    [Fact]
    public async Task An_event_older_than_24_hours_creates_nothing()
    {
        await HandleDefault(TimeSpan.FromHours(25));

        Assert.Empty(_users.Users);
        Assert.Empty(_sender.RegistrationLinks);
        Assert.Empty(_tokens.Tokens);
        Assert.Contains(_u1.ToString(), _log.All);
        AssertNoPersonalData(_log.All);
    }

    [Fact]
    public async Task An_event_of_exactly_24_hours_is_already_stale()
    {
        await HandleDefault(TimeSpan.FromHours(24));

        Assert.Empty(_users.Users);
        Assert.Empty(_sender.RegistrationLinks);
    }

    [Fact]
    public async Task A_confirmed_account_that_has_the_email_blocks_the_event()
    {
        var other = Confirmed(Guid.NewGuid(), Email);
        var hash = other.PasswordHash;

        await HandleDefault(TimeSpan.FromHours(1));

        Assert.Equal(0, AccountsOf(_u1));
        Assert.Same(other, Assert.Single(_users.Users));
        Assert.Equal(hash, other.PasswordHash);
        Assert.True(other.IsEmailConfirmed);
        Assert.Empty(_sender.RegistrationLinks);
        Assert.Contains(_u1.ToString(), _log.All);
        AssertNoPersonalData(_log.All);
    }

    [Fact]
    public async Task An_unexpired_unconfirmed_registration_that_has_the_email_blocks_the_event()
    {
        var other = Unconfirmed(Guid.NewGuid(), Email, TimeSpan.FromHours(2));

        await HandleDefault(TimeSpan.FromHours(1));

        Assert.Equal(0, AccountsOf(_u1));
        Assert.Same(other, Assert.Single(_users.Users));
        Assert.Empty(_sender.RegistrationLinks);
    }

    [Fact]
    public async Task The_email_of_an_expired_unconfirmed_registration_is_free()
    {
        var old = Unconfirmed(Guid.NewGuid(), Email, TimeSpan.FromHours(25));

        await HandleDefault(TimeSpan.FromHours(1));

        Assert.DoesNotContain(_users.Users, u => u.Id == old.Id);
        var user = Assert.Single(_users.Users);
        Assert.Equal(_u1, user.Id.Value);
        Assert.Equal(Email, user.Email);
        Assert.False(user.IsEmailConfirmed);
        Assert.Equal(RoleName.Regular, user.Role);
        Assert.Equal(Email, Assert.Single(_sender.RegistrationLinks).Email);
    }

    [Fact]
    public async Task A_repeated_event_creates_no_second_account()
    {
        await HandleDefault(TimeSpan.FromHours(1));
        await HandleDefault(TimeSpan.FromHours(1));

        Assert.Equal(1, AccountsOf(_u1));
        Assert.Equal(1, OpenLinksOf(_u1));
        Assert.Single(_sender.RegistrationLinks);
    }

    [Fact]
    public async Task A_repeated_delivery_of_the_same_event_id_changes_nothing()
    {
        var eventId = Guid.NewGuid();
        await Handle(_u1, Email, Name, TimeSpan.FromHours(1), eventId);
        await Handle(_u1, Email, Name, TimeSpan.FromHours(1), eventId);

        Assert.Equal(1, AccountsOf(_u1));
        Assert.Single(_sender.RegistrationLinks);
    }

    [Fact]
    public async Task A_failed_send_fails_the_delivery()
    {
        _sender.SendException = new InvalidOperationException("smtp down");

        await Assert.ThrowsAsync<InvalidOperationException>(() => HandleDefault(TimeSpan.FromHours(1)));
    }

    [Fact]
    public async Task A_failed_send_leaves_no_account_no_link_and_no_inbox_row_and_the_next_delivery_works()
    {
        _sender.SendException = new InvalidOperationException("smtp down");
        await Assert.ThrowsAsync<InvalidOperationException>(() => HandleDefault(TimeSpan.FromHours(1)));
        Assert.Equal(0, _uow.SaveCount);

        _sender.SendException = null;
        _users.Users.Clear();
        _tokens.Tokens.Clear();
        await HandleDefault(TimeSpan.FromHours(1));

        Assert.Equal(1, AccountsOf(_u1));
        Assert.Equal(Email, Assert.Single(_sender.RegistrationLinks).Email);
    }

    [Fact]
    public async Task The_account_the_link_and_the_inbox_row_are_committed_together()
    {
        await HandleDefault(TimeSpan.FromHours(1));

        Assert.Equal(1, AccountsOf(_u1));
        Assert.Equal(1, OpenLinksOf(_u1));
        Assert.Equal(0, _uow.SaveCount);
    }

    [Fact]
    public async Task Logs_and_events_hold_no_personal_data_no_password_and_no_token()
    {
        await HandleDefault(TimeSpan.FromHours(1));

        var token = Assert.Single(_sender.RegistrationLinks).Token;
        Assert.Contains(_u1.ToString(), _log.All);
        AssertNoPersonalData(_log.All);
        Assert.DoesNotContain("dummy", _log.All, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(token, _log.All);
        Assert.DoesNotContain(PasswordResetTokenSecret.Hash(token), _log.All);
        Assert.DoesNotContain(Assert.Single(_users.Users).PasswordHash, _log.All);
    }

    [Fact]
    public async Task Logs_hold_no_personal_data_no_password_and_no_token_when_the_send_fails()
    {
        _sender.SendException = new InvalidOperationException("smtp down");

        await Assert.ThrowsAnyAsync<Exception>(() => HandleDefault(TimeSpan.FromHours(1)));

        AssertNoPersonalData(_log.All);
        Assert.DoesNotContain("dummy", _log.All, StringComparison.OrdinalIgnoreCase);
        foreach (var token in _tokens.Tokens)
            Assert.DoesNotContain(token.TokenHash, _log.All);
    }

    [Theory]
    [InlineData("empty", "ada@example.org", "Ada Lovelace")]
    [InlineData("u1", "not-an-email", "Ada Lovelace")]
    [InlineData("u1", "ada@example.org", "   ")]
    public async Task An_event_that_cannot_make_an_account_is_skipped_without_an_error(
        string user, string email, string name)
    {
        var id = user == "empty" ? Guid.Empty : _u1;

        await Handle(id, email, name, TimeSpan.FromHours(1));

        Assert.Empty(_users.Users);
        Assert.Empty(_sender.RegistrationLinks);
        Assert.Empty(_tokens.Tokens);
    }

    [Fact]
    public async Task The_http_registration_still_creates_an_account_and_sends_the_link()
    {
        var handler = new RegisterHandler(_users, new AccountEmails(_tokens, _sender, _uow));

        var result = await handler.ExecuteAsync(new RegisterCommand("ada@example.org", "Ada Lovelace"));

        Assert.True(result.IsSuccess);
        var user = Assert.Single(_users.Users);
        Assert.Equal(Email, user.Email);
        Assert.False(user.IsEmailConfirmed);
        Assert.Equal(RoleName.Regular, user.Role);
        Assert.Equal(user.CreatedAt.AddHours(24), Assert.Single(_sender.RegistrationLinks).ExpiresAt);
        Assert.Equal(1, _uow.SaveCount);
    }

    [Fact]
    public async Task The_link_of_the_event_sets_the_first_password()
    {
        await HandleDefault(TimeSpan.FromHours(1));
        var token = Assert.Single(_sender.RegistrationLinks).Token;
        var reset = new ResetPasswordHandler(
            _users, _tokens, new FakeRefreshTokenRepository(), _hasher, new FakeUnitOfWork(),
            new FakeCrossDomainEventBus(), _time);

        var result = await reset.ExecuteAsync(new ResetPasswordCommand(token, "dummy-Passw0rd1!"));

        Assert.True(result.IsSuccess);
        Assert.True(_users.Users.Single(u => u.Id.Value == _u1).IsEmailConfirmed);
        var login = await NewLogin().ExecuteAsync(new LoginCommand(Email, "dummy-Passw0rd1!", "127.0.0.1"));
        Assert.True(login.IsSuccess);
    }
}
