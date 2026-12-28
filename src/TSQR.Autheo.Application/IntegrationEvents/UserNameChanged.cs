using TSQR.Common.Messaging;

namespace TSQR.Autheo.Application.IntegrationEvents;

[IntegrationEventName("UserNameChanged")]
public sealed record UserNameChanged : IntegrationEvent
{
    public Guid UserId { get; init; }
    public string FullName { get; init; } = "";
    public int NameVersion { get; init; }
}
