using TSQR.Autheo.Application.Commands;
using TSQR.Autheo.Application.IntegrationEvents;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Domain;
using TSQR.Common.Errors;

namespace TSQR.Autheo.Tests;

public class PasswordLinkRevocationOnEmailChangeTests
{
    private const string Password = "dummy-Passw0rd";
    private const string NewPassword = "dummy-Another1Passw0rd";

    private readonly FakeUserRepository _users = new();
    private readonly FakePasswordResetTokenRepository _tokens = new();
    private readonly FakeEmailSender _sender = new();
    private readonly FakeUnitOfWork _uow = new();
    private readonly FakeCrossDomainEventBus _bus = new();
    private readonly FakePasswordHasher _hasher = new();
    private readonly ManualTimeProvider _time = new();
    private readonly CapturingLogger<UserEmailChangedHandler> _log = new();
    private readonly User _ada;
    private readonly string _adaLink;

    public PasswordLinkRevocationOnEmailChangeTests()
    {
        _ada = Seed("ada@example.org", "Ada Lovelace", emailVersion: 1);
        _adaLink = RequestLinkAsync(_ada).GetAwaiter().GetResult();
    }

    private User Seed(string email, string name, int emailVersion = 1) =>
        Add(User.Rehydrate(
            new UserId(Guid.NewGuid()), email, _hasher.Hash(Password), name, RoleName.Regular,
            isActive: true, isEmailConfirmed: true,
            createdAt: DateTime.UtcNow.AddDays(-30), updatedAt: DateTime.UtcNow.AddDays(-30),
            lastLoginAt: null, rowVersion: 1, emailVersion: emailVersion, nameVersion: 1));

    private User Add(User user)
    {
        _users.Users.Add(user);
        return user;
    }

    private AccountEmails Emails() => new(_tokens, _sender, _uow);

    private async Task<string> RequestLinkAsync(User user)
    {
        var before = _sender.Sent.Count + _sender.RegistrationLinks.Count;
        await Emails().SendPasswordLinkAsync(user);
        var all = _sender.Sent.Concat(_sender.RegistrationLinks).ToList();
        Assert.Equal(before + 1, all.Count);
        return (user.IsEmailConfirmed ? _sender.Sent : _sender.RegistrationLinks).Last().Token;
    }

    private ChangeEmailHandler ChangeHandler() => new(_users, _tokens, _uow);

    private UserEmailChangedHandler EventHandler() => new(_users, _tokens, _bus, _time, _log);

    private Task<TSQR.Common.Results.Result> ChangeEmail(Guid userId, string email) =>
        ChangeHandler().ExecuteAsync(new ChangeEmailCommand(userId, email));

    private Task EmailChanged(Guid userId, string email, int version) =>
        EventHandler().HandleAsync(
            new UserEmailChanged
            {
                EventId = Guid.NewGuid(),
                OccurredOn = DateTime.UtcNow,
                UserId = userId,
                NewEmail = email,
                EmailVersion = version,
            },
            CancellationToken.None);

    private Task<TSQR.Common.Results.Result> SetPassword(string token) =>
        new ResetPasswordHandler(
            _users, _tokens, new FakeRefreshTokenRepository(), _hasher, _uow, _bus, _time)
            .ExecuteAsync(new ResetPasswordCommand(token, NewPassword));

    private PasswordResetToken LinkOf(string token) =>
        _tokens.Tokens.Single(t => t.TokenHash == PasswordResetTokenSecret.Hash(token));

    private User Stored(User user) => _users.Users.Single(u => u.Id.Value == user.Id.Value);

    private async Task AssertCancelledAndRefused(string token)
    {
        Assert.True(LinkOf(token).IsUsed);
        var result = await SetPassword(token);
        Assert.True(result.IsFailure);
        Assert.IsType<ValidationError>(result.Error);
    }

    private void AssertStillValid(string token)
    {
        Assert.False(LinkOf(token).IsUsed);
        Assert.True(LinkOf(token).IsValid);
    }

    [Fact]
    public async Task A_change_email_command_cancels_the_open_link()
    {
        var result = await ChangeEmail(_ada.Id.Value, "ada.new@example.org");

        Assert.True(result.IsSuccess);
        await AssertCancelledAndRefused(_adaLink);
    }

    [Fact]
    public async Task A_change_email_command_cancels_the_links_of_that_user_only()
    {
        var grace = Seed("grace@example.org", "Grace Hopper");
        var graceLink = await RequestLinkAsync(grace);

        await ChangeEmail(_ada.Id.Value, "ada.new@example.org");

        Assert.True(LinkOf(_adaLink).IsUsed);
        AssertStillValid(graceLink);
    }

    [Theory]
    [InlineData("ada@example.org")]
    [InlineData(" ADA@Example.org ")]
    public async Task A_change_email_command_with_the_same_address_cancels_no_link(string email)
    {
        await ChangeEmail(_ada.Id.Value, email);

        AssertStillValid(_adaLink);
    }

    [Fact]
    public async Task A_change_email_command_with_an_invalid_email_cancels_no_link()
    {
        var result = await ChangeEmail(_ada.Id.Value, "not-an-email");

        Assert.IsType<ValidationError>(result.Error);
        AssertStillValid(_adaLink);
    }

    [Fact]
    public async Task A_change_email_command_for_an_unknown_user_cancels_no_link()
    {
        var result = await ChangeEmail(Guid.NewGuid(), "ada.new@example.org");

        Assert.IsType<NotFoundError>(result.Error);
        AssertStillValid(_adaLink);
    }

    [Fact]
    public async Task A_change_email_command_to_an_address_of_another_user_cancels_no_link()
    {
        Seed("grace@example.org", "Grace Hopper");

        var result = await ChangeEmail(_ada.Id.Value, "grace@example.org");

        Assert.IsType<ValidationError>(result.Error);
        AssertStillValid(_adaLink);
    }

    [Fact]
    public async Task A_newer_UserEmailChanged_event_cancels_the_open_link()
    {
        await EmailChanged(_ada.Id.Value, "ada.new@example.org", 2);

        await AssertCancelledAndRefused(_adaLink);
    }

    [Fact]
    public async Task A_late_UserEmailChanged_event_cancels_no_link()
    {
        await EmailChanged(_ada.Id.Value, "ada.new@example.org", 3);
        var fresh = await RequestLinkAsync(Stored(_ada));

        await EmailChanged(_ada.Id.Value, "ada.old@example.org", 2);

        AssertStillValid(fresh);
    }

    [Fact]
    public async Task A_repeated_UserEmailChanged_event_cancels_no_link()
    {
        await EmailChanged(_ada.Id.Value, "other@example.org", 1);

        AssertStillValid(_adaLink);
    }

    [Fact]
    public async Task A_newer_version_with_the_same_email_cancels_no_link()
    {
        await EmailChanged(_ada.Id.Value, " Ada@Example.org ", 2);

        Assert.Equal(2, Stored(_ada).EmailVersion);
        AssertStillValid(_adaLink);
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("")]
    public async Task An_invalid_UserEmailChanged_event_cancels_no_link(string email)
    {
        await EmailChanged(_ada.Id.Value, email, 2);

        AssertStillValid(_adaLink);
    }

    [Fact]
    public async Task A_UserEmailChanged_event_for_an_unknown_user_cancels_no_link()
    {
        await EmailChanged(Guid.NewGuid(), "ada.new@example.org", 2);
        await EmailChanged(Guid.Empty, "ada.new@example.org", 2);

        AssertStillValid(_adaLink);
    }

    [Fact]
    public async Task A_rejected_UserEmailChanged_event_keeps_the_open_link_valid()
    {
        Seed("grace@example.org", "Grace Hopper");

        await EmailChanged(_ada.Id.Value, "grace@example.org", 2);

        Assert.IsType<UserEmailChangeRejected>(Assert.Single(_bus.Published));
        AssertStillValid(_adaLink);
    }

    [Fact]
    public async Task A_link_that_the_user_requests_after_the_change_works()
    {
        await EmailChanged(_ada.Id.Value, "ada.new@example.org", 2);

        await new ForgotPasswordHandler(_users, Emails()).ExecuteAsync(new ForgotPasswordCommand("ada.new@example.org"));
        var fresh = _sender.Sent.Last();

        Assert.Equal("ada.new@example.org", fresh.Email);
        var old = await SetPassword(_adaLink);
        Assert.True(old.IsFailure);
        var result = await SetPassword(fresh.Token);
        Assert.True(result.IsSuccess);
        Assert.Equal(_hasher.Hash(NewPassword), Stored(_ada).PasswordHash);
    }

    [Fact]
    public async Task An_unconfirmed_user_gets_a_new_link_after_the_email_changed()
    {
        var pending = Add(TestUsers.Unconfirmed("new.member@example.org", TimeSpan.FromHours(1)));
        var oldLink = await RequestLinkAsync(pending);

        await EmailChanged(pending.Id.Value, "member@example.org", 1);
        await new ForgotPasswordHandler(_users, Emails()).ExecuteAsync(new ForgotPasswordCommand("member@example.org"));
        var fresh = _sender.RegistrationLinks.Last();

        Assert.Equal("member@example.org", fresh.Email);
        var old = await SetPassword(oldLink);
        Assert.True(old.IsFailure);
        var result = await SetPassword(fresh.Token);
        Assert.True(result.IsSuccess);
        Assert.True(Stored(pending).IsEmailConfirmed);
    }

    [Fact]
    public async Task The_log_of_an_applied_email_change_shows_the_UserId_only()
    {
        await EmailChanged(_ada.Id.Value, "ada.new@example.org", 2);

        var text = string.Join("\n", _log.Entries.Select(e => e.Message));
        Assert.Contains(_ada.Id.Value.ToString(), text);
        Assert.DoesNotContain("@", text);
        Assert.DoesNotContain("ada.new", text);
        Assert.DoesNotContain("Lovelace", text);
        Assert.DoesNotContain(_adaLink, text);
    }
}
