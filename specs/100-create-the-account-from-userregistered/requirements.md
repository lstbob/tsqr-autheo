# Requirements

- REQ-1 (event): When the autheo service receives a UserRegistered event that is less than 24 hours old and no account has the UserId or the email, the autheo service shall create an unconfirmed Regular account with the UserId of the event, the trimmed lower-case Email, the trimmed FullName and no usable password.
- REQ-2 (event): When the autheo service creates the account for a UserRegistered event, the autheo service shall send one registration link to the Email of the event that expires 24 hours after the OccurredOn time of the event.
- REQ-3 (unwanted): If a UserRegistered event is 24 hours old or older at the time of handling, then the autheo service shall create no account and send no link.
- REQ-4 (unwanted): If a different account that is confirmed or not expired has the Email of a UserRegistered event, then the autheo service shall create no account and send no link.
- REQ-5 (unwanted): If an account with the UserId of a UserRegistered event already exists, then the autheo service shall create no second account and send no link.
- REQ-6 (unwanted): If the registration link of a UserRegistered event cannot be sent, then the autheo service shall fail the delivery and roll back the account, the link and the inbox row of that delivery.
- REQ-7 (ubiquitous): The autheo service shall commit the account, the registration link and the inbox row of one UserRegistered delivery in one database transaction.
- REQ-8 (ubiquitous): The autheo service shall log the UserId and no email address and no full name when it handles a UserRegistered event.
- REQ-9 (ubiquitous): The autheo service shall publish no event and write no log line that contains a password, a password hash or a link token when it handles a UserRegistered event.
- REQ-10 (event): When the Email of a UserRegistered event belongs only to an expired, unconfirmed registration, the autheo service shall remove that registration and create the account of the event.
- REQ-11 (unwanted): If a UserRegistered event has an empty UserId, an invalid Email or an invalid FullName, then the autheo service shall create no account, send no link and complete the delivery without an error.
- REQ-12 (optional): Where the configuration sets RabbitMq:Host, the autheo service shall register one handler for the UserRegistered event with the integration event consumer.
- REQ-13 (ubiquitous): The autheo service shall keep the endpoint POST /api/auth/register with its current behaviour.
- REQ-14 (event): When a user opens the link of a UserRegistered account and sets a password, the autheo service shall confirm the account and accept a sign-in with that email and password.
