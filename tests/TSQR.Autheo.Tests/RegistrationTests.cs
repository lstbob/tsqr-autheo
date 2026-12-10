using TSQR.Autheo.Application.Commands;
using TSQR.Autheo.Domain;

namespace TSQR.Autheo.Tests;

public class RegistrationTests
{
    [Fact]
    public async Task Register_AlwaysCreatesRegularUser()
    {
        var repo = new FakeUserRepository();
        var uow = new FakeUnitOfWork();
        var handler = new RegisterHandler(repo, new FakePasswordHasher(), uow);

        var result = await handler.ExecuteAsync(
            new RegisterCommand("New@Example.COM", "Correct-Horse-42", " New User "));

        Assert.True(result.IsSuccess);
        Assert.Equal("new@example.com", result.Value.Email);
        Assert.Equal("New User", result.Value.FullName);
        Assert.Equal("Regular", result.Value.Role);

        var user = Assert.Single(repo.Users);
        Assert.Equal(RoleName.Regular, user.Role);
        Assert.Equal("hashed:Correct-Horse-42", user.PasswordHash);
        Assert.Equal(1, uow.SaveCount);
    }

    [Fact]
    public async Task Register_DuplicateEmail_DoesNotSave()
    {
        var repo = new FakeUserRepository();
        repo.Users.Add(NewUser("taken@example.com"));
        var uow = new FakeUnitOfWork();
        var handler = new RegisterHandler(repo, new FakePasswordHasher(), uow);

        var result = await handler.ExecuteAsync(
            new RegisterCommand("TAKEN@example.com", "Correct-Horse-42", "New User"));

        Assert.True(result.IsFailure);
        Assert.Single(repo.Users);
        Assert.Equal(0, uow.SaveCount);
    }

    [Theory]
    [InlineData("Abcdefgh-12")]
    [InlineData("")]
    public async Task Register_RejectsShortPassword(string password)
    {
        var repo = new FakeUserRepository();
        var uow = new FakeUnitOfWork();
        var handler = new RegisterHandler(repo, new FakePasswordHasher(), uow);

        var result = await handler.ExecuteAsync(
            new RegisterCommand("new@example.com", password, "New User"));

        Assert.True(result.IsFailure);
        Assert.Empty(repo.Users);
        Assert.Equal(0, uow.SaveCount);
        if (password.Length > 0)
            Assert.Equal("Password must be at least 12 characters.", result.Error.Message);
    }

    [Fact]
    public async Task Register_AcceptsTwelveCharacterPassword()
    {
        var repo = new FakeUserRepository();
        var handler = new RegisterHandler(repo, new FakePasswordHasher(), new FakeUnitOfWork());

        var result = await handler.ExecuteAsync(
            new RegisterCommand("new@example.com", "Abcdefgh-123", "New User"));

        Assert.True(result.IsSuccess);
        Assert.Single(repo.Users);
    }

    [Theory]
    [InlineData("PASSWORD1234")]
    [InlineData("password1234")]
    public async Task Register_RejectsCommonPassword(string password)
    {
        var repo = new FakeUserRepository();
        var uow = new FakeUnitOfWork();
        var handler = new RegisterHandler(repo, new FakePasswordHasher(), uow);

        var result = await handler.ExecuteAsync(
            new RegisterCommand("new@example.com", password, "New User"));

        Assert.True(result.IsFailure);
        Assert.Equal("This password is too common. Choose a different password.", result.Error.Message);
        Assert.Empty(repo.Users);
        Assert.Equal(0, uow.SaveCount);
    }

    private static User NewUser(string email) =>
        User.Create(
            new UserId(Guid.NewGuid()),
            email,
            "password-hash",
            "Existing User",
            RoleName.Regular).Value;
}
