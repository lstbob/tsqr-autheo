using TSQR.Common.Messaging;

namespace TSQR.Autheo.Application.IntegrationEvents;

[IntegrationEventName("UserEmailChanged")]
public sealed record UserEmailChanged : IntegrationEvent
{
    public Guid UserId { get; init; }
    public string NewEmail { get; init; } = "";
    public int EmailVersion { get; init; }
}
