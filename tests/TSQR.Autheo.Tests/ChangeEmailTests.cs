using TSQR.Autheo.Application.Commands;
using TSQR.Autheo.Domain;
using TSQR.Common.Errors;
using TSQR.Common.Results;

namespace TSQR.Autheo.Tests;

public class ChangeEmailTests
{
    [Fact]
    public async Task ChangeEmail_UpdatesEmailAndMarksItConfirmed()
    {
        var user = NewUser("old@example.com", isEmailConfirmed: false);
        var repo = new FakeUserRepository();
        repo.Users.Add(user);
        var uow = new FakeUnitOfWork();
        var handler = new ChangeEmailHandler(repo, uow);

        var result = await handler.ExecuteAsync(
            new ChangeEmailCommand(user.Id.Value, " New@Example.COM "));

        Assert.True(result.IsSuccess);
        Assert.Equal("new@example.com", user.Email);
        Assert.True(user.IsEmailConfirmed);
        Assert.Equal(1, uow.SaveCount);
    }

    [Fact]
    public async Task ChangeEmail_DuplicateEmail_ReturnsValidationError()
    {
        var user = NewUser("old@example.com");
        var other = NewUser("taken@example.com");
        var repo = new FakeUserRepository();
        repo.Users.AddRange([user, other]);
        var uow = new FakeUnitOfWork();
        var handler = new ChangeEmailHandler(repo, uow);

        var result = await handler.ExecuteAsync(
            new ChangeEmailCommand(user.Id.Value, "taken@example.com"));

        Assert.True(result.IsFailure);
        Assert.IsType<ValidationError>(result.Error);
        Assert.Equal(0, uow.SaveCount);
    }

    [Fact]
    public async Task ChangeEmail_UserNotFound_ReturnsNotFound()
    {
        var handler = new ChangeEmailHandler(new FakeUserRepository(), new FakeUnitOfWork());

        var result = await handler.ExecuteAsync(
            new ChangeEmailCommand(Guid.NewGuid(), "new@example.com"));

        Assert.True(result.IsFailure);
        Assert.IsType<NotFoundError>(result.Error);
    }

    [Fact]
    public async Task ChangeEmail_InvalidEmail_ReturnsValidationError()
    {
        var user = NewUser("old@example.com");
        var repo = new FakeUserRepository();
        repo.Users.Add(user);
        var handler = new ChangeEmailHandler(repo, new FakeUnitOfWork());

        var result = await handler.ExecuteAsync(
            new ChangeEmailCommand(user.Id.Value, "not-an-email"));

        Assert.True(result.IsFailure);
        Assert.IsType<ValidationError>(result.Error);
    }

    [Fact]
    public void User_ChangeEmail_NormalizesAndConfirms()
    {
        var user = NewUser("old@example.com", isEmailConfirmed: false);

        user.ChangeEmail(" New@Example.COM ");

        Assert.Equal("new@example.com", user.Email);
        Assert.True(user.IsEmailConfirmed);
    }

    [Fact]
    public void User_ChangeEmail_RejectsInvalidAddress()
    {
        var user = NewUser("old@example.com");

        Assert.Throws<ArgumentException>(() => user.ChangeEmail("not-an-email"));
        Assert.Equal("old@example.com", user.Email);
    }

    private static User NewUser(string email, bool isEmailConfirmed = true) =>
        User.Create(
            new UserId(Guid.NewGuid()),
            email,
            "password-hash",
            "Test User",
            RoleName.Regular,
            isEmailConfirmed: isEmailConfirmed);

    private sealed class FakeUserRepository : IUserRepository
    {
        public List<User> Users { get; } = [];

        public Task<User?> GetByIdAsync(
            UserId id,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Users.FirstOrDefault(u => u.Id.Value == id.Value));

        public Task<User?> GetByEmailAsync(
            string email,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Users.FirstOrDefault(u => u.Email == email));

        public Task AddAsync(
            User user,
            CancellationToken cancellationToken = default)
        {
            Users.Add(user);
            return Task.CompletedTask;
        }

        public void Update(User user) { }
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public int SaveCount { get; private set; }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            SaveCount++;
            return Task.FromResult(0);
        }
    }
}
