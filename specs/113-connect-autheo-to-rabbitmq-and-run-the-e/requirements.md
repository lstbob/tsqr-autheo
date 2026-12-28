# Requirements

- REQ-1 (optional): Where the configuration sets RabbitMq:Host, the autheo service shall register the integration event consumer with the service name tsqr-autheo and one handler each for MemberJoinedCommunity and MemberLeftCommunity.
- REQ-2 (unwanted): If the configuration sets no RabbitMq:Host, then the autheo service shall register no broker service and no integration event handler.
- REQ-3 (event): When the broker delivers a MemberJoinedCommunity event, the autheo service shall commit the inbox row and the active membership of the subject in the event's community in one transaction.
- REQ-4 (event): When the broker delivers a MemberLeftCommunity event, the autheo service shall commit the inbox row and the left membership of the subject in the event's community in one transaction.
- REQ-5 (unwanted): If the broker delivers an event id that the inbox already holds for the consumer tsqr-autheo, then the autheo service shall leave the projection and the inbox unchanged.
- REQ-6 (ubiquitous): The autheo service shall check the inbox exactly once for each delivery, under the consumer name tsqr-autheo.
- REQ-7 (unwanted): If a handler or the commit fails for a delivery, then the autheo service shall roll back the inbox row and the projection change of that delivery.
- REQ-8 (unwanted): If the broker is unreachable when the autheo service starts, then the autheo service shall start and sign users in.
- REQ-9 (state): While the consumer has not started because the broker is unreachable, the autheo service shall repeat the consumer start in the background with a delay until it succeeds.
