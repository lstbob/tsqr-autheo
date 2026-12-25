using TSQR.Autheo.Application.Commands;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Domain;

namespace TSQR.Autheo.Tests;

public class RegistrationTests
{
    private readonly FakeUserRepository _users = new();
    private readonly FakePasswordResetTokenRepository _tokens = new();
    private readonly FakeEmailSender _sender = new();
    private readonly FakeUnitOfWork _uow = new();

    private RegisterHandler NewHandler() => new(_users, new AccountEmails(_tokens, _sender, _uow));

    [Fact]
    public async Task Register_CreatesUnconfirmedRegularUserAndSendsLink()
    {
        var result = await NewHandler().ExecuteAsync(new RegisterCommand("New@Example.COM ", " New User "));

        Assert.True(result.IsSuccess);
        var user = Assert.Single(_users.Users);
        Assert.Equal("new@example.com", user.Email);
        Assert.Equal("New User", user.FullName);
        Assert.Equal(RoleName.Regular, user.Role);
        Assert.False(user.IsEmailConfirmed);
        Assert.Equal(1, _uow.SaveCount);

        var sent = Assert.Single(_sender.RegistrationLinks);
        var stored = Assert.Single(_tokens.Tokens);
        Assert.Equal("new@example.com", sent.Email);
        Assert.Equal(PasswordResetTokenSecret.Hash(sent.Token), stored.TokenHash);
        Assert.Equal(user.CreatedAt.AddHours(24), stored.ExpiresAt);
        Assert.Empty(_sender.Sent);
    }

    [Fact]
    public void Register_StoresHashThatNoPasswordMatches()
    {
        var user = User.Register(new UserId(Guid.NewGuid()), "new@example.com", "New User").Value;

        var hasher = new Pbkdf2PasswordHasher(1);

        Assert.False(hasher.Verify(user.PasswordHash, user.PasswordHash));
        Assert.False(hasher.Verify("", user.PasswordHash));
    }

    [Fact]
    public async Task Register_ConfirmedEmail_SendsAccountExistsAndChangesNothing()
    {
        var existing = NewUser("taken@example.com");
        _users.Users.Add(existing);

        var result = await NewHandler().ExecuteAsync(new RegisterCommand("TAKEN@example.com", "New User"));

        Assert.True(result.IsSuccess);
        Assert.Same(existing, Assert.Single(_users.Users));
        Assert.Equal("taken@example.com", Assert.Single(_sender.AccountExists));
        Assert.Empty(_sender.RegistrationLinks);
        Assert.Empty(_tokens.Tokens);
    }

    [Fact]
    public async Task Register_PendingRegistration_SendsNewLinkWithoutMoreTime()
    {
        var pending = TestUsers.Unconfirmed("new@example.com", TimeSpan.FromHours(23));
        _users.Users.Add(pending);
        var oldLink = PasswordResetToken.Create(pending.Id.Value, "old-hash", pending.RegistrationExpiresAt);
        _tokens.Tokens.Add(oldLink);

        var result = await NewHandler().ExecuteAsync(new RegisterCommand("new@example.com", "New User"));

        Assert.True(result.IsSuccess);
        Assert.Same(pending, Assert.Single(_users.Users));
        Assert.True(oldLink.IsUsed);
        Assert.Equal(pending.RegistrationExpiresAt, Assert.Single(_sender.RegistrationLinks).ExpiresAt);
        Assert.Empty(_sender.AccountExists);
    }

    [Fact]
    public async Task Register_ExpiredRegistration_FreesTheAddress()
    {
        var expired = TestUsers.Unconfirmed("new@example.com", TimeSpan.FromHours(24));
        _users.Users.Add(expired);

        var result = await NewHandler().ExecuteAsync(new RegisterCommand("new@example.com", "New User"));

        Assert.True(result.IsSuccess);
        var user = Assert.Single(_users.Users);
        Assert.NotEqual(expired.Id.Value, user.Id.Value);
        Assert.Equal("New User", user.FullName);
        Assert.Single(_sender.RegistrationLinks);
    }

    [Fact]
    public async Task Register_LosesRace_GivesTheSameAnswer()
    {
        _users.AddLosesRace = true;

        var result = await NewHandler().ExecuteAsync(new RegisterCommand("new@example.com", "New User"));

        Assert.True(result.IsSuccess);
        Assert.Empty(_sender.RegistrationLinks);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Register_DeliveryFailure_GivesTheSameAnswer(bool known)
    {
        if (known)
            _users.Users.Add(NewUser("user@example.com"));
        _sender.SendException = new InvalidOperationException("SMTP unavailable");

        var result = await NewHandler().ExecuteAsync(new RegisterCommand("user@example.com", "New User"));

        Assert.True(result.IsSuccess);
    }

    [Theory]
    [InlineData("", "New User")]
    [InlineData("not-an-email", "New User")]
    [InlineData("new@example.com", " ")]
    public async Task Register_InvalidInput_IsRejected(string email, string fullName)
    {
        var result = await NewHandler().ExecuteAsync(new RegisterCommand(email, fullName));

        Assert.True(result.IsFailure);
        Assert.Empty(_users.Users);
        Assert.Equal(0, _uow.SaveCount);
    }

    [Theory]
    [InlineData("new@example.com")]
    [InlineData("taken@example.com")]
    public async Task Register_LongName_IsRejectedForKnownAndUnknownEmail(string email)
    {
        _users.Users.Add(NewUser("taken@example.com"));

        var result = await NewHandler().ExecuteAsync(new RegisterCommand(email, new string('x', 301)));

        Assert.True(result.IsFailure);
        Assert.Equal("Full name must be at most 300 characters.", result.Error.Message);
    }

    private static User NewUser(string email) =>
        User.Create(
            new UserId(Guid.NewGuid()),
            email,
            "password-hash",
            "Existing User",
            RoleName.Regular).Value;
}
