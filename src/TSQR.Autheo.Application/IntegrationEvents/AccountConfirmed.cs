using System.Security.Cryptography;
using System.Text;
using TSQR.Common.Messaging;

namespace TSQR.Autheo.Application.IntegrationEvents;

[IntegrationEventName("AccountConfirmed")]
public sealed record AccountConfirmed : IntegrationEvent
{
    public Guid UserId { get; init; }
    public string Email { get; init; } = "";
    public string FullName { get; init; } = "";

    public static AccountConfirmed For(Guid userId, string email, string fullName, DateTime occurredOn) =>
        new()
        {
            EventId = DeterministicId(userId, email),
            OccurredOn = occurredOn,
            UserId = userId,
            Email = email,
            FullName = fullName,
        };

    private static Guid DeterministicId(Guid userId, string email)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"AccountConfirmed|{userId:D}|{email}"));
        var bytes = hash.AsSpan(0, 16).ToArray();
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x80);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes, bigEndian: true);
    }
}
