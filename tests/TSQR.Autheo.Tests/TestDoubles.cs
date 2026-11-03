using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Domain;

namespace TSQR.Autheo.Tests;

internal sealed class FakeUserRepository : IUserRepository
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

internal sealed class FakeUnitOfWork : IUnitOfWork
{
    public int SaveCount { get; private set; }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        SaveCount++;
        return Task.FromResult(0);
    }
}

internal sealed class FakePasswordHasher : IPasswordHasher
{
    public string Hash(string password) => $"hashed:{password}";

    public bool Verify(string password, string storedHash) =>
        storedHash == Hash(password);
}

internal sealed class FakeEmailSender : IEmailSender
{
    public List<SentReset> Sent { get; } = [];
    public Exception? SendException { get; set; }

    public Task SendPasswordResetAsync(
        string email,
        string token,
        DateTime expiresAt,
        CancellationToken ct = default)
    {
        if (SendException is not null)
            throw SendException;

        Sent.Add(new SentReset(email, token, expiresAt));
        return Task.CompletedTask;
    }

    public sealed record SentReset(string Email, string Token, DateTime ExpiresAt);
}

internal sealed class FakePasswordResetTokenRepository : IPasswordResetTokenRepository
{
    public List<PasswordResetToken> Tokens { get; } = [];
    public int RevokeAllCount { get; private set; }

    public Task AddAsync(
        PasswordResetToken token,
        CancellationToken ct = default)
    {
        Tokens.Add(token);
        return Task.CompletedTask;
    }

    public Task<PasswordResetToken?> GetByTokenHashAsync(
        string tokenHash,
        CancellationToken ct = default) =>
        Task.FromResult(Tokens.FirstOrDefault(t => t.TokenHash == tokenHash));

    public Task UpdateAsync(
        PasswordResetToken token,
        CancellationToken ct = default) =>
        Task.CompletedTask;

    public Task RevokeAllForUserAsync(
        Guid userId,
        CancellationToken ct = default)
    {
        RevokeAllCount++;
        foreach (var token in Tokens.Where(t => t.UserId == userId && !t.IsUsed))
            token.MarkAsUsed();

        return Task.CompletedTask;
    }
}
