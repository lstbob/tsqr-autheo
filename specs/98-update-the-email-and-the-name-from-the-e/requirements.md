# Requirements

- REQ-1 (event): When the autheo service receives a UserEmailChanged event whose EmailVersion is greater than the stored email version of the user, the autheo service shall store the trimmed, lower-case NewEmail and that EmailVersion for the user.
- REQ-2 (unwanted): If a UserEmailChanged event has an EmailVersion that is equal to or lower than the stored email version of the user, then the autheo service shall keep the stored email and the stored email version of the user.
- REQ-3 (event): When the autheo service has stored the NewEmail of a UserEmailChanged event, the autheo service shall accept a sign-in with the new email and the password of the user.
- REQ-4 (event): When the autheo service has stored the NewEmail of a UserEmailChanged event, the autheo service shall refuse a sign-in with the old email.
- REQ-5 (unwanted): If another user who is not an expired, unconfirmed registration has the NewEmail of a newer UserEmailChanged event, then the autheo service shall keep the stored email and the stored email version of the user.
- REQ-6 (unwanted): If another user who is not an expired, unconfirmed registration has the NewEmail of a newer UserEmailChanged event, then the autheo service shall write one UserEmailChangeRejected event with the UserId, the RejectedEmail and the EmailVersion of the refused event to the outbox.
- REQ-7 (event): When the NewEmail of a newer UserEmailChanged event belongs only to an expired, unconfirmed registration, the autheo service shall remove that registration and store the NewEmail for the user.
- REQ-8 (event): When the autheo service receives a UserNameChanged event whose NameVersion is greater than the stored name version of the user, the autheo service shall store the trimmed FullName and that NameVersion for the user.
- REQ-9 (unwanted): If a UserNameChanged event has a NameVersion that is equal to or lower than the stored name version of the user, then the autheo service shall keep the stored full name of the user.
- REQ-10 (event): When the autheo service issues an access token after it stored a new full name, the autheo service shall set the name claim to the new full name.
- REQ-11 (unwanted): If a UserEmailChanged or UserNameChanged event names an unknown user or an empty user id, or carries an invalid email or full name, then the autheo service shall change no user.
- REQ-12 (ubiquitous): The autheo service shall commit the user change, the inbox row and the UserEmailChangeRejected outbox row of one event in one database transaction.
- REQ-13 (ubiquitous): The autheo service shall log the UserId and no email or full name when it handles a UserEmailChanged or UserNameChanged event.
- REQ-14 (ubiquitous): The autheo service shall publish the UserEmailChangeRejected event with the event name and routing key UserEmailChangeRejected.
