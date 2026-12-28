using System.Security.Cryptography;
using System.Text;
using TSQR.Common.Messaging;

namespace TSQR.Autheo.Application.IntegrationEvents;

[IntegrationEventName("UserEmailChangeRejected")]
public sealed record UserEmailChangeRejected : IntegrationEvent
{
    public Guid UserId { get; init; }
    public string RejectedEmail { get; init; } = "";
    public int EmailVersion { get; init; }

    public static UserEmailChangeRejected For(Guid userId, string rejectedEmail, int emailVersion, DateTime occurredOn) =>
        new()
        {
            EventId = DeterministicId(userId, rejectedEmail, emailVersion),
            OccurredOn = occurredOn,
            UserId = userId,
            RejectedEmail = rejectedEmail,
            EmailVersion = emailVersion,
        };

    private static Guid DeterministicId(Guid userId, string rejectedEmail, int emailVersion)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"UserEmailChangeRejected|{userId:D}|{rejectedEmail}|{emailVersion}"));
        var bytes = hash.AsSpan(0, 16).ToArray();
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x80);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes, bigEndian: true);
    }
}
