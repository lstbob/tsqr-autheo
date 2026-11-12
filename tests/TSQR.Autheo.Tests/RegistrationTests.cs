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
            new RegisterCommand("New@Example.COM", "secret1", " New User ", null));

        Assert.True(result.IsSuccess);
        Assert.Equal("new@example.com", result.Value.Email);
        Assert.Equal("New User", result.Value.FullName);
        Assert.Equal("Regular", result.Value.Role);

        var user = Assert.Single(repo.Users);
        Assert.Equal(RoleName.Regular, user.Role);
        Assert.Equal("hashed:secret1", user.PasswordHash);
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
            new RegisterCommand("TAKEN@example.com", "secret1", "New User", null));

        Assert.True(result.IsFailure);
        Assert.Single(repo.Users);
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
