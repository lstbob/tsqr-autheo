using TSQR.Autheo.Application.Commands;
using TSQR.Autheo.Domain;
using TSQR.Common.Errors;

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
            new RegisterCommand("New@Example.COM", "Secret-Passw0rd-1", " New User "));

        Assert.True(result.IsSuccess);
        Assert.Equal("new@example.com", result.Value.Email);
        Assert.Equal("New User", result.Value.FullName);
        Assert.Equal("Regular", result.Value.Role);

        var user = Assert.Single(repo.Users);
        Assert.Equal(RoleName.Regular, user.Role);
        Assert.Equal("hashed:Secret-Passw0rd-1", user.PasswordHash);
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
            new RegisterCommand("TAKEN@example.com", "Secret-Passw0rd-1", "New User"));

        Assert.True(result.IsFailure);
        Assert.Single(repo.Users);
        Assert.Equal(0, uow.SaveCount);
    }

    [Fact]
    public async Task Register_ShortPassword_ReturnsValidationAndDoesNotSave()
    {
        var repo = new FakeUserRepository();
        var uow = new FakeUnitOfWork();
        var handler = new RegisterHandler(repo, new FakePasswordHasher(), uow);

        var result = await handler.ExecuteAsync(
            new RegisterCommand("new@example.com", new string('a', 11), "New User"));

        Assert.True(result.IsFailure);
        var error = Assert.IsType<ValidationError>(result.Error);
        Assert.Equal("Password", error.Code);
        Assert.Equal("Password must be at least 12 characters.", error.Message);
        Assert.Empty(repo.Users);
        Assert.Equal(0, uow.SaveCount);
    }

    [Fact]
    public async Task Register_BlockedPassword_ReturnsValidationAndDoesNotSave()
    {
        var repo = new FakeUserRepository();
        var uow = new FakeUnitOfWork();
        var handler = new RegisterHandler(repo, new FakePasswordHasher(), uow);

        var result = await handler.ExecuteAsync(
            new RegisterCommand("new@example.com", "Password1234", "New User"));

        Assert.True(result.IsFailure);
        var error = Assert.IsType<ValidationError>(result.Error);
        Assert.Equal("Password is too common. Choose a different password.", error.Message);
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
