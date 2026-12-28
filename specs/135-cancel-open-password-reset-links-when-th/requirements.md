# Requirements

- REQ-1 (event): When the autheo service changes the email of a user to a different address through the change-email command, the autheo service shall revoke all open password links of the user in the same transaction.
- REQ-2 (event): When the autheo service stores a different email from a UserEmailChanged event with a newer EmailVersion, the autheo service shall revoke all open password links of the user in the same transaction.
- REQ-3 (unwanted): If a change-email command names the email that the user already has, then the autheo service shall keep the open password links of the user.
- REQ-4 (unwanted): If a change-email command fails because the email is invalid, the user is unknown or another user holds the address, then the autheo service shall keep the open password links of the user.
- REQ-5 (unwanted): If a UserEmailChanged event has an EmailVersion that is equal to or lower than the stored email version of the user, then the autheo service shall keep the open password links of the user.
- REQ-6 (unwanted): If a UserEmailChanged event with a newer EmailVersion carries the email that the user already has, then the autheo service shall keep the open password links of the user.
- REQ-7 (unwanted): If a UserEmailChanged event has an invalid email, an empty user id or an unknown user, then the autheo service shall keep the open password links of the user.
- REQ-8 (unwanted): If a UserEmailChanged event is rejected because another user holds the new email, then the autheo service shall keep the open password links of the user.
- REQ-9 (event): When a user requests a password link after an email change, the autheo service shall issue a link that sets the password of the user.
- REQ-10 (state): While a user is unconfirmed, the autheo service shall issue a new password link to that user after an email change.
- REQ-11 (event): When the autheo service revokes password links because of an email change, the autheo service shall log the UserId and no email address.
- REQ-12 (event): When a password link was revoked by an email change, the autheo service shall refuse to set a password with that link.
