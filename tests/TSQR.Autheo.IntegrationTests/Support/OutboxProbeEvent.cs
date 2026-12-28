using TSQR.Common.Messaging;

namespace TSQR.Autheo.IntegrationTests;

[IntegrationEventName(EventName)]
public sealed record OutboxProbeEvent : IntegrationEvent
{
    public const string EventName = "AutheoOutboxProbe";

    public string Note { get; init; } = "";

    public static OutboxProbeEvent New(string note = "probe") =>
        new() { EventId = Guid.NewGuid(), OccurredOn = DateTime.UtcNow, Note = note };
}
