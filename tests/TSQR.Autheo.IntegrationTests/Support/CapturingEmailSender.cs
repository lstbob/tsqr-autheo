using System.Collections.Concurrent;
using TSQR.Autheo.Application.Services;

namespace TSQR.Autheo.IntegrationTests;

public sealed class CapturingEmailSender : IEmailSender
{
    private readonly ConcurrentQueue<SentReset> _sent = new();

    public IReadOnlyCollection<SentReset> Sent => _sent.ToArray();

    public Task SendPasswordResetAsync(
        string email,
        string token,
        DateTime expiresAt,
        CancellationToken ct = default)
    {
        _sent.Enqueue(new SentReset(email, token, expiresAt));
        return Task.CompletedTask;
    }

    public sealed record SentReset(string Email, string Token, DateTime ExpiresAt);
}
