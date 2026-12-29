using System.Collections.Concurrent;
using TSQR.Autheo.Application.Services;

namespace TSQR.Autheo.IntegrationTests;

public sealed class CapturingEmailSender : IEmailSender
{
    private readonly ConcurrentQueue<SentReset> _sent = new();

    private readonly ConcurrentQueue<SentReset> _registrationLinks = new();
    private readonly ConcurrentQueue<string> _accountExists = new();

    private int _failedAttempts;

    public Exception? SendException { get; set; }

    public int FailedAttempts => Volatile.Read(ref _failedAttempts);

    public IReadOnlyCollection<SentReset> Sent => _sent.ToArray();
    public IReadOnlyCollection<SentReset> RegistrationLinks => _registrationLinks.ToArray();
    public IReadOnlyCollection<string> AccountExists => _accountExists.ToArray();

    public Task SendPasswordResetAsync(
        string email,
        string token,
        DateTime expiresAt,
        CancellationToken ct = default)
    {
        _sent.Enqueue(new SentReset(email, token, expiresAt));
        return Task.CompletedTask;
    }

    public Task SendRegistrationLinkAsync(
        string email,
        string token,
        DateTime expiresAt,
        CancellationToken ct = default)
    {
        if (SendException is not null)
        {
            Interlocked.Increment(ref _failedAttempts);
            throw SendException;
        }

        _registrationLinks.Enqueue(new SentReset(email, token, expiresAt));
        return Task.CompletedTask;
    }

    public Task SendAccountExistsAsync(string email, CancellationToken ct = default)
    {
        _accountExists.Enqueue(email);
        return Task.CompletedTask;
    }

    public sealed record SentReset(string Email, string Token, DateTime ExpiresAt);
}
