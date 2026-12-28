# Requirements

- REQ-1 (optional): Where the configuration sets RabbitMq:Host, the autheo service shall register the RabbitMQ integration event transport and the outbox publisher as a hosted service.
- REQ-2 (unwanted): If the configuration sets no RabbitMq:Host, then the autheo service shall register no broker service and no outbox publisher.
- REQ-3 (event): When a command publishes an integration event, the autheo service shall insert the outbox message of the event in the transaction of that command.
- REQ-4 (unwanted): If a command rolls back, then the autheo service shall keep no outbox message for the events of that command.
- REQ-5 (event): When the outbox publisher publishes a due outbox message to the broker, the autheo service shall set the processed time of that message.
- REQ-6 (unwanted): If publishing one outbox message fails, then the autheo service shall store the error and the attempt count of that message and publish the next due message.
- REQ-7 (unwanted): If the broker is unreachable when the autheo service starts, then the autheo service shall start and sign users in.
- REQ-8 (state): While the outbox publisher has not started because the broker is unreachable, the autheo service shall repeat the publisher start in the background with a delay until it succeeds.
- REQ-9 (ubiquitous): The autheo service shall load the scripts of the folder ../migrations/tsqr_autheo in file-name order, after the infra scripts, into the database of the integration test fixture.
- REQ-10 (ubiquitous): The autheo service shall use a password that contains dummy for the PostgreSQL and RabbitMQ containers of the integration test fixture.
