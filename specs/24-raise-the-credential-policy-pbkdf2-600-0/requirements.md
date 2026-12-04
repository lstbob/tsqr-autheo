# Requirements

- REQ-1 (ubiquitous): The Autheo service shall hash every new password with PBKDF2-HMAC-SHA256 and 600 000 iterations.
- REQ-2 (ubiquitous): The Autheo service shall accept a correct password against a stored hash that records fewer than 600 000 iterations.
- REQ-3 (event): When a user logs in successfully with a stored hash of fewer than 600 000 iterations, the Autheo service shall replace the stored hash with a hash of 600 000 iterations.
- REQ-4 (unwanted): If a password for registration, password change or password reset has fewer than 12 characters, then the Autheo service shall reject the request with a validation error.
- REQ-5 (unwanted): If a password for registration, password change or password reset has more than 128 characters, then the Autheo service shall reject the request with a validation error.
- REQ-6 (unwanted): If a password for registration, password change or password reset matches an entry of the common-password block-list without regard to case, then the Autheo service shall reject the request with a validation error.
- REQ-7 (event): When an email collects 5 failed login attempts within 15 minutes, the Autheo service shall lock logins for that email for 15 minutes.
- REQ-8 (state): While logins for an email are locked, the Autheo service shall reject every login for that email with the error code AccountLocked, also with the correct password.
- REQ-9 (event): When a user logs in successfully, the Autheo service shall clear the failed-attempt count for that email.
- REQ-10 (event): When a failed login occurs 15 minutes or more after the first failure of the current window, the Autheo service shall start a new failed-attempt count at 1.
- REQ-11 (ubiquitous): The Autheo service shall count failed login attempts for an unknown email in the same way as for a known email.
- REQ-12 (event): When a password reset completes, the Autheo service shall revoke every active refresh token of the user.
- REQ-13 (event): When a password change completes, the Autheo service shall revoke every active refresh token of the user.
- REQ-14 (unwanted): If a password change has a wrong current password, then the Autheo service shall keep every refresh token of the user active.
- REQ-15 (unwanted): If the login email belongs to no user or to an inactive user, then the Autheo service shall run one password verification against a dummy hash with the current iteration count before it rejects the login.
