using System.IdentityModel.Tokens.Jwt;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TSQR.Autheo.Application.Commands;
using TSQR.Autheo.Application.IntegrationEvents;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Domain;
using TSQR.Common.Errors;

namespace TSQR.Autheo.Tests;

public class UserProfileEventsTests
{
    private const string Password = "dummy-Passw0rd";

    private readonly FakeUserRepository _users = new();
    private readonly FakeCrossDomainEventBus _bus = new();
    private readonly FakePasswordHasher _hasher = new();
    private readonly ManualTimeProvider _time = new();
    private readonly CapturingLogger<UserEmailChangedHandler> _emailLog = new();
    private readonly CapturingLogger<UserNameChangedHandler> _nameLog = new();
    private readonly User _ada;

    public UserProfileEventsTests()
    {
        _ada = Seed("ada@example.org", "Ada Lovelace", emailVersion: 1, nameVersion: 1);
    }

    private User Seed(string email, string fullName, int emailVersion = 0, int nameVersion = 0, bool confirmed = true)
    {
        var user = User.Rehydrate(
            new UserId(Guid.NewGuid()), email, _hasher.Hash(Password), fullName, RoleName.Regular,
            isActive: true, isEmailConfirmed: confirmed,
            createdAt: _time.GetUtcNow().UtcDateTime.AddDays(-30),
            updatedAt: _time.GetUtcNow().UtcDateTime.AddDays(-30),
            lastLoginAt: null, rowVersion: 1, emailVersion: emailVersion, nameVersion: nameVersion);
        _users.Users.Add(user);
        return user;
    }

    private User Registration(string email, TimeSpan age)
    {
        var created = _time.GetUtcNow().UtcDateTime - age;
        var user = User.Rehydrate(
            new UserId(Guid.NewGuid()), email, "!", "Unconfirmed User", RoleName.Regular,
            true, false, created, created, null);
        _users.Users.Add(user);
        return user;
    }

    private UserEmailChangedHandler EmailHandler() => new(_users, _bus, _time, _emailLog);

    private UserNameChangedHandler NameHandler() => new(_users, _nameLog);

    private Task EmailChanged(Guid userId, string email, int version) =>
        EmailHandler().HandleAsync(
            new UserEmailChanged
            {
                EventId = Guid.NewGuid(),
                OccurredOn = DateTime.UtcNow,
                UserId = userId,
                NewEmail = email,
                EmailVersion = version,
            },
            CancellationToken.None);

    private Task NameChanged(Guid userId, string name, int version) =>
        NameHandler().HandleAsync(
            new UserNameChanged
            {
                EventId = Guid.NewGuid(),
                OccurredOn = DateTime.UtcNow,
                UserId = userId,
                FullName = name,
                NameVersion = version,
            },
            CancellationToken.None);

    private User Stored => _users.Users.Single(u => u.Id.Value == _ada.Id.Value);

    private static User Fresh(int emailVersion = 1, int nameVersion = 1) =>
        User.Rehydrate(
            new UserId(Guid.NewGuid()), "ada@example.org", "h", "Ada Lovelace", RoleName.Regular,
            true, true, DateTime.UtcNow, DateTime.UtcNow, null, 1, emailVersion, nameVersion);

    [Fact]
    public void ApplyEmailFromIdentity_with_newer_version_sets_normalised_email_and_version()
    {
        var user = Fresh();

        var result = user.ApplyEmailFromIdentity(" Ada.L@Example.org ", 2);

        Assert.True(result.IsSuccess);
        Assert.True(result.Value);
        Assert.Equal("ada.l@example.org", user.Email);
        Assert.Equal(2, user.EmailVersion);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0)]
    public void ApplyEmailFromIdentity_with_equal_or_lower_version_changes_nothing(int version)
    {
        var user = Fresh();

        var result = user.ApplyEmailFromIdentity("other@example.org", version);

        Assert.True(result.IsSuccess);
        Assert.False(result.Value);
        Assert.Equal("ada@example.org", user.Email);
        Assert.Equal(1, user.EmailVersion);
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("   ")]
    public void ApplyEmailFromIdentity_with_invalid_email_returns_validation_error(string email)
    {
        var user = Fresh();

        var result = user.ApplyEmailFromIdentity(email, 2);

        Assert.True(result.IsFailure);
        Assert.IsType<ValidationError>(result.Error);
        Assert.Equal("ada@example.org", user.Email);
        Assert.Equal(1, user.EmailVersion);
    }

    [Fact]
    public void ApplyEmailFromIdentity_keeps_email_confirmation_unchanged()
    {
        var confirmed = Fresh();
        var unconfirmed = User.Rehydrate(
            new UserId(Guid.NewGuid()), "u@example.org", "!", "U", RoleName.Regular,
            true, false, DateTime.UtcNow, DateTime.UtcNow, null, 1, 0, 0);

        confirmed.ApplyEmailFromIdentity("new@example.org", 2);
        unconfirmed.ApplyEmailFromIdentity("new2@example.org", 1);

        Assert.True(confirmed.IsEmailConfirmed);
        Assert.False(unconfirmed.IsEmailConfirmed);
    }

    [Fact]
    public void ApplyNameFromIdentity_with_newer_version_sets_trimmed_name_and_version()
    {
        var user = Fresh();

        var result = user.ApplyNameFromIdentity("  Augusta Ada King  ", 2);

        Assert.True(result.Value);
        Assert.Equal("Augusta Ada King", user.FullName);
        Assert.Equal(2, user.NameVersion);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0)]
    public void ApplyNameFromIdentity_with_stale_version_changes_nothing(int version)
    {
        var user = Fresh();

        var result = user.ApplyNameFromIdentity("Ada Byron", version);

        Assert.False(result.Value);
        Assert.Equal("Ada Lovelace", user.FullName);
        Assert.Equal(1, user.NameVersion);
    }

    [Theory]
    [InlineData("   ")]
    [InlineData("")]
    public void ApplyNameFromIdentity_with_blank_or_too_long_name_returns_validation_error(string name)
    {
        var user = Fresh();

        var blank = user.ApplyNameFromIdentity(name, 2);
        var tooLong = user.ApplyNameFromIdentity(new string('x', 301), 2);

        Assert.IsType<ValidationError>(blank.Error);
        Assert.IsType<ValidationError>(tooLong.Error);
        Assert.Equal("Ada Lovelace", user.FullName);
        Assert.Equal(1, user.NameVersion);
    }

    [Fact]
    public async Task A_newer_email_version_replaces_the_email()
    {
        await EmailChanged(_ada.Id.Value, " Ada.L@Example.org ", 2);

        Assert.Equal("ada.l@example.org", Stored.Email);
        Assert.Equal(2, Stored.EmailVersion);
        Assert.Equal(1, _users.UpdateCount);
        Assert.Empty(_bus.Published);
    }

    [Fact]
    public async Task A_late_email_event_does_not_bring_back_an_old_email()
    {
        await EmailChanged(_ada.Id.Value, "ada.new@example.org", 3);
        var updates = _users.UpdateCount;

        await EmailChanged(_ada.Id.Value, "ada.old@example.org", 2);

        Assert.Equal("ada.new@example.org", Stored.Email);
        Assert.Equal(3, Stored.EmailVersion);
        Assert.Equal(updates, _users.UpdateCount);
        Assert.Empty(_bus.Published);
    }

    [Fact]
    public async Task A_repeated_email_version_changes_nothing()
    {
        await EmailChanged(_ada.Id.Value, "other@example.org", 1);

        Assert.Equal("ada@example.org", Stored.Email);
        Assert.Equal(1, Stored.EmailVersion);
        Assert.Equal(0, _users.UpdateCount);
        Assert.Empty(_bus.Published);
    }

    [Fact]
    public async Task Only_the_new_email_signs_in_after_the_change()
    {
        await EmailChanged(_ada.Id.Value, "ada.l@example.org", 2);
        var login = new LoginHandler(
            _users, new FakeRefreshTokenRepository(), _hasher, new FakeJwtTokenService(),
            new FakeCommunityResolver { CommunityId = 1 }, new StaticRoleGrantSource(),
            new InMemoryLoginAttemptTracker(new AccountLockoutOptions(), TimeProvider.System),
            new FakeUnitOfWork());

        var fresh = await login.ExecuteAsync(new LoginCommand("ada.l@example.org", Password, "127.0.0.1"));
        var old = await login.ExecuteAsync(new LoginCommand("ada@example.org", Password, "127.0.0.1"));

        Assert.True(fresh.IsSuccess);
        Assert.True(old.IsFailure);
    }

    [Fact]
    public async Task An_email_that_another_user_has_is_rejected()
    {
        Seed("grace@example.org", "Grace Hopper", emailVersion: 1, nameVersion: 1);

        await EmailChanged(_ada.Id.Value, "grace@example.org", 2);

        Assert.Equal("ada@example.org", Stored.Email);
        Assert.Equal(1, Stored.EmailVersion);
        var rejected = Assert.IsType<UserEmailChangeRejected>(Assert.Single(_bus.Published));
        Assert.Equal(_ada.Id.Value, rejected.UserId);
        Assert.Equal("grace@example.org", rejected.RejectedEmail);
        Assert.Equal(2, rejected.EmailVersion);
        Assert.Equal(2, _users.Users.Count);
    }

    [Fact]
    public async Task The_email_of_an_expired_unconfirmed_registration_is_free()
    {
        var registration = Registration("grace@example.org", TimeSpan.FromDays(1) + TimeSpan.FromMinutes(1));

        await EmailChanged(_ada.Id.Value, "grace@example.org", 2);

        Assert.Equal("grace@example.org", Stored.Email);
        Assert.Equal(2, Stored.EmailVersion);
        Assert.DoesNotContain(_users.Users, u => u.Id.Value == registration.Id.Value);
        Assert.Empty(_bus.Published);
    }

    [Fact]
    public async Task A_not_yet_expired_unconfirmed_registration_still_blocks_the_email()
    {
        var registration = Registration("grace@example.org", TimeSpan.FromHours(1));

        await EmailChanged(_ada.Id.Value, "grace@example.org", 2);

        Assert.Equal("ada@example.org", Stored.Email);
        Assert.Contains(_users.Users, u => u.Id.Value == registration.Id.Value);
        Assert.IsType<UserEmailChangeRejected>(Assert.Single(_bus.Published));
    }

    [Fact]
    public async Task A_newer_name_version_replaces_the_name()
    {
        await NameChanged(_ada.Id.Value, "  Augusta Ada King  ", 2);

        Assert.Equal("Augusta Ada King", Stored.FullName);
        Assert.Equal(2, Stored.NameVersion);
    }

    [Fact]
    public async Task A_late_name_event_does_not_bring_back_an_old_name()
    {
        await NameChanged(_ada.Id.Value, "Augusta Ada King", 3);

        await NameChanged(_ada.Id.Value, "Ada Byron", 2);

        Assert.Equal("Augusta Ada King", Stored.FullName);
        Assert.Equal(3, Stored.NameVersion);
    }

    [Fact]
    public async Task The_next_token_carries_the_new_name()
    {
        await NameChanged(_ada.Id.Value, "Augusta Ada King", 2);
        var service = new JwtTokenService(Options.Create(new JwtOptions
        {
            Key = "test-key-at-least-32-characters-long!!",
            AllowSymmetricKey = true,
            Issuer = "tsqr-autheo",
            Audience = "tsqr-services",
            UserAudience = "tsqr-services",
            ExchangeSourceAudiences = "tsqr-services",
            AccessTokenExpirationMinutes = 15,
        }));
        var reloaded = (await _users.GetByIdAsync(_ada.Id))!;

        var (token, _, _) = service.IssueAccessToken(reloaded, 1, TestGrants.Legacy(reloaded), "127.0.0.1");

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);
        Assert.Equal("Augusta Ada King", jwt.Claims.Single(c => c.Type == "name").Value);
    }

    [Fact]
    public async Task Access_token_name_claim_uses_updated_full_name()
    {
        await The_next_token_carries_the_new_name();
    }

    public static IEnumerable<object[]> Unappliable => new[]
    {
        new object[] { "email", "x@example.org", "unknown" },
        new object[] { "email", "x@example.org", "empty" },
        new object[] { "email", "not-an-email", "user" },
        new object[] { "name", "   ", "user" },
    };

    [Theory]
    [MemberData(nameof(Unappliable))]
    public async Task An_event_that_cannot_apply_changes_nothing(string kind, string value, string subject)
    {
        var id = subject switch
        {
            "unknown" => Guid.NewGuid(),
            "empty" => Guid.Empty,
            _ => _ada.Id.Value,
        };

        if (kind == "email")
            await EmailChanged(id, value, 2);
        else
            await NameChanged(id, value, 2);

        Assert.Equal("ada@example.org", Stored.Email);
        Assert.Equal("Ada Lovelace", Stored.FullName);
        Assert.Equal(1, Stored.EmailVersion);
        Assert.Equal(1, Stored.NameVersion);
        Assert.Equal(0, _users.UpdateCount);
        Assert.Empty(_bus.Published);
        var entries = kind == "email" ? _emailLog.Entries : _nameLog.Entries;
        Assert.Contains(entries, e => e.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task EmailChangedHandler_skips_unknown_user_and_empty_id()
    {
        await EmailChanged(Guid.NewGuid(), "x@example.org", 2);
        await EmailChanged(Guid.Empty, "x@example.org", 2);

        Assert.Equal(0, _users.UpdateCount);
        Assert.Empty(_bus.Published);
    }

    [Fact]
    public async Task The_change_the_inbox_row_and_the_outbox_row_commit_together()
    {
        var uow = new FakeUnitOfWork();
        Seed("grace@example.org", "Grace", 1, 1);

        await EmailChanged(_ada.Id.Value, "grace@example.org", 2);
        await NameChanged(_ada.Id.Value, "Ada K", 2);

        Assert.Equal(0, uow.SaveCount);
        Assert.Single(_bus.Published);
        foreach (var type in new[] { typeof(UserEmailChangedHandler), typeof(UserNameChangedHandler) })
        {
            var parameters = Assert.Single(type.GetConstructors()).GetParameters().Select(p => p.ParameterType.Name);
            Assert.DoesNotContain("IUnitOfWork", parameters);
            Assert.DoesNotContain("IInboxStore", parameters);
        }
    }

    [Fact]
    public async Task Handlers_never_commit_the_unit_of_work()
    {
        await The_change_the_inbox_row_and_the_outbox_row_commit_together();
    }

    [Fact]
    public async Task Logs_show_the_user_id_only()
    {
        Seed("grace@example.org", "Grace Hopper", 1, 1);

        await EmailChanged(_ada.Id.Value, "grace@example.org", 2);
        await NameChanged(_ada.Id.Value, "   ", 2);
        await EmailChanged(_ada.Id.Value, "not-an-email", 3);
        await EmailChanged(_ada.Id.Value, "late@example.org", 1);

        var all = _emailLog.All + _nameLog.All;
        Assert.Contains(_ada.Id.Value.ToString(), all);
        Assert.DoesNotContain("grace@example.org", all, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ada@example.org", all, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Ada Lovelace", all);
        Assert.DoesNotContain("not-an-email", all);
        Assert.DoesNotContain("late@example.org", all);
    }

    [Fact]
    public async Task Handlers_log_no_email_and_no_name()
    {
        await Logs_show_the_user_id_only();
    }

    [Fact]
    public void UserEmailChangeRejected_has_event_name_and_deterministic_event_id()
    {
        var userId = Guid.NewGuid();
        var at = DateTime.UtcNow;

        var first = UserEmailChangeRejected.For(userId, "grace@example.org", 2, at);
        var again = UserEmailChangeRejected.For(userId, "grace@example.org", 2, at.AddHours(1));
        var otherVersion = UserEmailChangeRejected.For(userId, "grace@example.org", 3, at);

        Assert.Equal(first.EventId, again.EventId);
        Assert.NotEqual(first.EventId, otherVersion.EventId);
        Assert.NotEqual(Guid.Empty, first.EventId);
        Assert.Equal((userId, "grace@example.org", 2), (first.UserId, first.RejectedEmail, first.EmailVersion));
        var attribute = typeof(UserEmailChangeRejected).GetCustomAttributesData()
            .Single(x => x.AttributeType.Name == "IntegrationEventNameAttribute");
        Assert.Equal("UserEmailChangeRejected", attribute.ConstructorArguments[0].Value);
    }
}
