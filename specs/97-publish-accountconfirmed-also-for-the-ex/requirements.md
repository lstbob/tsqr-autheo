# Requirements

- REQ-1 (event): When a user who has not confirmed the email address sets the first password with the registration link, the autheo service shall write one AccountConfirmed integration event with the user id and the normalised email of that user to the outbox in the transaction that stores the password.
- REQ-2 (unwanted): If the transaction that stores the first password rolls back, then the autheo service shall keep no AccountConfirmed outbox message for that user.
- REQ-3 (unwanted): If a user who has already confirmed the email address sets a new password with a password link, then the autheo service shall write no AccountConfirmed event.
- REQ-4 (ubiquitous): The autheo service shall publish the AccountConfirmed event with the event name and routing key AccountConfirmed.
- REQ-5 (event): When the AccountConfirmed backfill job runs, the autheo service shall write one AccountConfirmed event with the current email to the outbox for each user who has confirmed the email address.
- REQ-6 (unwanted): If an AccountConfirmed event for the same user id and the same email is already in the outbox, then the autheo service shall add no second outbox message for it.
- REQ-7 (unwanted): If a user has not confirmed the email address, then the autheo service shall leave that user out of the AccountConfirmed backfill job.
- REQ-8 (optional): Where the configuration sets AccountConfirmedBackfill:Enabled to true, the autheo service shall run the AccountConfirmed backfill job once in the background after start.
- REQ-9 (unwanted): If the configuration does not set AccountConfirmedBackfill:Enabled to true, then the autheo service shall register no AccountConfirmed backfill job.
- REQ-10 (event): When the email comparison script finds the same trimmed, lower-case email in identity for every confirmed autheo user, the autheo service shall exit the email comparison script with status 0.
- REQ-11 (unwanted): If a confirmed autheo user has no identity profile email or a different one, then the autheo service shall print the user id of that user without the email and exit the email comparison script with a non-zero status.
