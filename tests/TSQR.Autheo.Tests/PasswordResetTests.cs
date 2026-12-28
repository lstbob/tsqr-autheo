using TSQR.Autheo.Application.Commands;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Domain;
using TSQR.Common.Errors;

namespace TSQR.Autheo.Tests;

public class PasswordResetTests
{
    [Fact]
    public async Task ForgotPassword_KnownEmail_PersistsHashAndSendsRawToken()
    {
        var user = NewUser("user@example.com");
        var userRepo = new FakeUserRepository();
        userRepo.Users.Add(user);
        var tokenRepo = new FakePasswordResetTokenRepository();
        var sender = new FakeEmailSender();
        var uow = new FakeUnitOfWork();
        var handler = new ForgotPasswordHandler(
            userRepo, new AccountEmails(tokenRepo, sender, uow));

        var result = await handler.ExecuteAsync(
            new ForgotPasswordCommand(" User@Example.COM "));

        Assert.True(result.IsSuccess);
        Assert.Equal(1, tokenRepo.RevokeAllCount);
        Assert.Equal(1, uow.SaveCount);
        Assert.Single(tokenRepo.Tokens);
        Assert.Single(sender.Sent);

        var stored = tokenRepo.Tokens[0];
        var sent = sender.Sent[0];
        Assert.Equal("user@example.com", sent.Email);
        Assert.Equal(64, sent.Token.Length);
        Assert.NotEqual(sent.Token, stored.TokenHash);
        Assert.Equal(PasswordResetTokenSecret.Hash(sent.Token), stored.TokenHash);
        Assert.True(stored.ExpiresAt > DateTime.UtcNow);
    }

    [Fact]
    public async Task ForgotPassword_UnknownEmail_StaysSilentAndDoesNotSave()
    {
        var tokenRepo = new FakePasswordResetTokenRepository();
        var sender = new FakeEmailSender();
        var uow = new FakeUnitOfWork();
        var handler = new ForgotPasswordHandler(
            new FakeUserRepository(), new AccountEmails(tokenRepo, sender, uow));

        var result = await handler.ExecuteAsync(
            new ForgotPasswordCommand("missing@example.com"));

        Assert.True(result.IsSuccess);
        Assert.Empty(tokenRepo.Tokens);
        Assert.Empty(sender.Sent);
        Assert.Equal(0, tokenRepo.RevokeAllCount);
        Assert.Equal(0, uow.SaveCount);
    }

    [Fact]
    public async Task ForgotPassword_RevokesPreviousTokens()
    {
        var user = NewUser("user@example.com");
        var userRepo = new FakeUserRepository();
        userRepo.Users.Add(user);
        var tokenRepo = new FakePasswordResetTokenRepository();
        var oldToken = PasswordResetToken.Create(
            user.Id.Value, "old-hash", DateTime.UtcNow.AddHours(1));
        tokenRepo.Tokens.Add(oldToken);
        var handler = new ForgotPasswordHandler(
            userRepo, new AccountEmails(tokenRepo, new FakeEmailSender(), new FakeUnitOfWork()));

        var result = await handler.ExecuteAsync(
            new ForgotPasswordCommand(user.Email));

        Assert.True(result.IsSuccess);
        Assert.True(oldToken.IsUsed);
        Assert.NotNull(oldToken.UsedAt);
        Assert.Equal(2, tokenRepo.Tokens.Count);
    }

    [Fact]
    public async Task ForgotPassword_DeliveryFailure_StillReturnsSuccess()
    {
        var user = NewUser("user@example.com");
        var userRepo = new FakeUserRepository();
        userRepo.Users.Add(user);
        var tokenRepo = new FakePasswordResetTokenRepository();
        var sender = new FakeEmailSender
        {
            SendException = new InvalidOperationException("SMTP unavailable"),
        };
        var uow = new FakeUnitOfWork();
        var handler = new ForgotPasswordHandler(
            userRepo, new AccountEmails(tokenRepo, sender, uow));

        var result = await handler.ExecuteAsync(
            new ForgotPasswordCommand(user.Email));

        Assert.True(result.IsSuccess);
        Assert.Single(tokenRepo.Tokens);
        Assert.Equal(1, uow.SaveCount);
    }

    [Fact]
    public async Task ResetPassword_ValidToken_ChangesPasswordAndConsumesToken()
    {
        var user = NewUser("user@example.com");
        var userRepo = new FakeUserRepository();
        userRepo.Users.Add(user);
        var rawToken = PasswordResetTokenSecret.Create();
        var resetToken = PasswordResetToken.Create(
            user.Id.Value,
            PasswordResetTokenSecret.Hash(rawToken),
            DateTime.UtcNow.AddHours(1));
        var tokenRepo = new FakePasswordResetTokenRepository();
        tokenRepo.Tokens.Add(resetToken);
        var uow = new FakeUnitOfWork();
        var handler = new ResetPasswordHandler(
            userRepo, tokenRepo, new FakeRefreshTokenRepository(), new FakePasswordHasher(), uow, new FakeCrossDomainEventBus(), TimeProvider.System);

        var result = await handler.ExecuteAsync(
            new ResetPasswordCommand(rawToken, "Correct-Horse-42"));

        Assert.True(result.IsSuccess);
        Assert.Equal("hashed:Correct-Horse-42", user.PasswordHash);
        Assert.True(resetToken.IsUsed);
        Assert.NotNull(resetToken.UsedAt);
        Assert.Equal(1, uow.SaveCount);
    }

    [Fact]
    public async Task ForgotPassword_UnconfirmedUser_SendsRegistrationLinkUntilRegistrationExpires()
    {
        var user = TestUsers.Unconfirmed("new@example.com", TimeSpan.FromHours(20));
        var userRepo = new FakeUserRepository();
        userRepo.Users.Add(user);
        var tokenRepo = new FakePasswordResetTokenRepository();
        var sender = new FakeEmailSender();
        var handler = new ForgotPasswordHandler(
            userRepo, new AccountEmails(tokenRepo, sender, new FakeUnitOfWork()));

        var result = await handler.ExecuteAsync(new ForgotPasswordCommand(user.Email));

        Assert.True(result.IsSuccess);
        Assert.Empty(sender.Sent);
        Assert.Equal(user.RegistrationExpiresAt, Assert.Single(sender.RegistrationLinks).ExpiresAt);
        Assert.Equal(user.RegistrationExpiresAt, Assert.Single(tokenRepo.Tokens).ExpiresAt);
    }

    [Fact]
    public async Task ForgotPassword_ExpiredRegistration_StaysSilent()
    {
        var userRepo = new FakeUserRepository();
        userRepo.Users.Add(TestUsers.Unconfirmed("old@example.com", TimeSpan.FromHours(25)));
        var tokenRepo = new FakePasswordResetTokenRepository();
        var sender = new FakeEmailSender();
        var handler = new ForgotPasswordHandler(
            userRepo, new AccountEmails(tokenRepo, sender, new FakeUnitOfWork()));

        var result = await handler.ExecuteAsync(new ForgotPasswordCommand("old@example.com"));

        Assert.True(result.IsSuccess);
        Assert.Empty(tokenRepo.Tokens);
        Assert.Empty(sender.RegistrationLinks);
    }

    [Fact]
    public async Task ResetPassword_FirstPassword_ConfirmsEmail()
    {
        var user = TestUsers.Unconfirmed("new@example.com", TimeSpan.FromHours(1));
        var userRepo = new FakeUserRepository();
        userRepo.Users.Add(user);
        var rawToken = PasswordResetTokenSecret.Create();
        var tokenRepo = new FakePasswordResetTokenRepository();
        tokenRepo.Tokens.Add(PasswordResetToken.Create(
            user.Id.Value, PasswordResetTokenSecret.Hash(rawToken), user.RegistrationExpiresAt));
        var handler = new ResetPasswordHandler(
            userRepo, tokenRepo, new FakeRefreshTokenRepository(), new FakePasswordHasher(), new FakeUnitOfWork(), new FakeCrossDomainEventBus(), TimeProvider.System);

        var result = await handler.ExecuteAsync(new ResetPasswordCommand(rawToken, "Correct-Horse-42"));

        Assert.True(result.IsSuccess);
        Assert.True(user.IsEmailConfirmed);
        Assert.Equal("hashed:Correct-Horse-42", user.PasswordHash);
    }

    [Fact]
    public async Task ResetPassword_ExpiredToken_ReturnsValidationAndDoesNotSave()
    {
        var user = NewUser("user@example.com");
        var userRepo = new FakeUserRepository();
        userRepo.Users.Add(user);
        var rawToken = PasswordResetTokenSecret.Create();
        var resetToken = PasswordResetToken.Create(
            user.Id.Value,
            PasswordResetTokenSecret.Hash(rawToken),
            DateTime.UtcNow.AddMinutes(-1));
        var tokenRepo = new FakePasswordResetTokenRepository();
        tokenRepo.Tokens.Add(resetToken);
        var uow = new FakeUnitOfWork();
        var handler = new ResetPasswordHandler(
            userRepo, tokenRepo, new FakeRefreshTokenRepository(), new FakePasswordHasher(), uow, new FakeCrossDomainEventBus(), TimeProvider.System);

        var result = await handler.ExecuteAsync(
            new ResetPasswordCommand(rawToken, "Correct-Horse-42"));

        Assert.True(result.IsFailure);
        Assert.IsType<ValidationError>(result.Error);
        Assert.False(resetToken.IsUsed);
        Assert.NotEqual("hashed:Correct-Horse-42", user.PasswordHash);
        Assert.Equal(0, uow.SaveCount);
    }

    [Fact]
    public async Task ResetPassword_ShortPassword_ReturnsValidation()
    {
        var userRepo = new FakeUserRepository();
        var tokenRepo = new FakePasswordResetTokenRepository();
        var uow = new FakeUnitOfWork();
        var handler = new ResetPasswordHandler(
            userRepo, tokenRepo, new FakeRefreshTokenRepository(), new FakePasswordHasher(), uow, new FakeCrossDomainEventBus(), TimeProvider.System);

        var result = await handler.ExecuteAsync(
            new ResetPasswordCommand("token", "short"));

        Assert.True(result.IsFailure);
        Assert.IsType<ValidationError>(result.Error);
        Assert.Equal(0, uow.SaveCount);
    }

    [Theory]
    [InlineData("Abcdefgh-12", "Password must be at least 12 characters.")]
    [InlineData("PASSWORD1234", "This password is too common. Choose a different password.")]
    public async Task Reset_RejectsShortOrCommonPassword(string password, string message)
    {
        var user = NewUser("user@example.com");
        var userRepo = new FakeUserRepository();
        userRepo.Users.Add(user);
        var rawToken = PasswordResetTokenSecret.Create();
        var resetToken = PasswordResetToken.Create(
            user.Id.Value,
            PasswordResetTokenSecret.Hash(rawToken),
            DateTime.UtcNow.AddHours(1));
        var tokenRepo = new FakePasswordResetTokenRepository();
        tokenRepo.Tokens.Add(resetToken);
        var refreshRepo = new FakeRefreshTokenRepository();
        await refreshRepo.AddAsync(NewRefreshToken(user, "r1"));
        var uow = new FakeUnitOfWork();
        var handler = new ResetPasswordHandler(
            userRepo, tokenRepo, refreshRepo, new FakePasswordHasher(), uow, new FakeCrossDomainEventBus(), TimeProvider.System);

        var result = await handler.ExecuteAsync(new ResetPasswordCommand(rawToken, password));

        Assert.True(result.IsFailure);
        Assert.IsType<ValidationError>(result.Error);
        Assert.Equal(message, result.Error.Message);
        Assert.Equal("password-hash", user.PasswordHash);
        Assert.False(resetToken.IsUsed);
        Assert.Equal(0, uow.SaveCount);
        Assert.All(refreshRepo.Snapshot(), t => Assert.Null(t.RevokedAt));
    }

    [Fact]
    public async Task Reset_Success_RevokesAllActiveRefreshTokensOfUser()
    {
        var user = NewUser("user@example.com");
        var other = NewUser("other@example.com");
        var userRepo = new FakeUserRepository();
        userRepo.Users.Add(user);
        userRepo.Users.Add(other);
        var rawToken = PasswordResetTokenSecret.Create();
        var tokenRepo = new FakePasswordResetTokenRepository();
        tokenRepo.Tokens.Add(PasswordResetToken.Create(
            user.Id.Value,
            PasswordResetTokenSecret.Hash(rawToken),
            DateTime.UtcNow.AddHours(1)));
        var refreshRepo = new FakeRefreshTokenRepository();
        await refreshRepo.AddAsync(NewRefreshToken(user, "u1"));
        await refreshRepo.AddAsync(NewRefreshToken(user, "u2"));
        await refreshRepo.AddAsync(NewRefreshToken(other, "o1"));
        var handler = new ResetPasswordHandler(
            userRepo, tokenRepo, refreshRepo, new FakePasswordHasher(), new FakeUnitOfWork(), new FakeCrossDomainEventBus(), TimeProvider.System);

        var result = await handler.ExecuteAsync(new ResetPasswordCommand(rawToken, "Correct-Horse-42"));

        Assert.True(result.IsSuccess);
        var tokens = refreshRepo.Snapshot();
        Assert.All(tokens.Where(t => t.UserId.Value == user.Id.Value), t => Assert.NotNull(t.RevokedAt));
        Assert.Null(Assert.Single(tokens, t => t.UserId.Value == other.Id.Value).RevokedAt);
    }

    [Fact]
    public async Task Reset_InvalidToken_RevokesNothing()
    {
        var user = NewUser("user@example.com");
        var userRepo = new FakeUserRepository();
        userRepo.Users.Add(user);
        var refreshRepo = new FakeRefreshTokenRepository();
        await refreshRepo.AddAsync(NewRefreshToken(user, "u1"));
        var handler = new ResetPasswordHandler(
            userRepo,
            new FakePasswordResetTokenRepository(),
            refreshRepo,
            new FakePasswordHasher(),
            new FakeUnitOfWork(), new FakeCrossDomainEventBus(), TimeProvider.System);

        var result = await handler.ExecuteAsync(
            new ResetPasswordCommand(PasswordResetTokenSecret.Create(), "Correct-Horse-42"));

        Assert.True(result.IsFailure);
        Assert.Null(Assert.Single(refreshRepo.Snapshot()).RevokedAt);
    }

    private static RefreshToken NewRefreshToken(User user, string hash) =>
        RefreshToken.Create(
            new RefreshTokenId(Guid.NewGuid()),
            user.Id,
            hash,
            DateTime.UtcNow.AddDays(7),
            "127.0.0.1").Value;

    private static User NewUser(string email) =>
        User.Create(
            new UserId(Guid.NewGuid()),
            email,
            "password-hash",
            "Test User",
            RoleName.Regular).Value;
}
