using TSQR.Common.Messaging;

namespace TSQR.Autheo.Application.IntegrationEvents;

[IntegrationEventName("UserRegistered")]
public sealed record UserRegistered : IntegrationEvent
{
    public Guid UserId { get; init; }
    public string Email { get; init; } = "";
    public string FullName { get; init; } = "";
}
