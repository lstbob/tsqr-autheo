# Requirements

- REQ-1 (ubiquitous): The autheo service shall hash every new password with PBKDF2-HMAC-SHA256 at 600000 iterations and store the iteration count as the first segment of the hash.
- REQ-2 (event): When a login succeeds for an account whose stored password hash uses fewer than 600000 iterations, the autheo service shall replace the stored hash with a 600000-iteration hash of the same password.
- REQ-3 (event): When a login succeeds for an account whose stored password hash already uses 600000 iterations, the autheo service shall keep the stored hash unchanged.
- REQ-4 (unwanted): If a password given at registration, password change or password reset is shorter than 12 characters, then the autheo service shall reject the request with the error "Password must be at least 12 characters.".
- REQ-5 (unwanted): If a password given at registration, password change or password reset matches an entry of the common-password block-list ignoring case, then the autheo service shall reject the request with the error "This password is too common. Choose a different password.".
- REQ-6 (event): When the fifth failed login for the same email occurs within 15 minutes of the first counted failure, the autheo service shall lock logins for that email for 15 minutes.
- REQ-7 (state): While logins for an email are locked, the autheo service shall reject every login for that email, including one with the correct password, with the error "Too many failed sign-in attempts. Try again later." and issue no tokens.
- REQ-8 (event): When 15 minutes have passed since an email was locked, the autheo service shall accept a login with the correct password for that email.
- REQ-9 (event): When a login succeeds, the autheo service shall reset the failed-login count for that email.
- REQ-10 (unwanted): If a failed login names an email that belongs to no account, then the autheo service shall count and lock that email the same way as an email of an existing account.
- REQ-11 (event): When a password reset succeeds, the autheo service shall revoke every active refresh token of that user.
- REQ-12 (event): When a password change succeeds, the autheo service shall revoke every active refresh token of that user.
- REQ-13 (unwanted): If a password change or password reset is rejected, then the autheo service shall leave the refresh tokens of the user unchanged.
- REQ-14 (unwanted): If a login names an email that belongs to no account, then the autheo service shall run one password verification against a dummy hash at the current iteration count before it rejects the login.
- REQ-15 (unwanted): If a login names an inactive account, then the autheo service shall run one password verification against the stored hash before it rejects the login.
- REQ-16 (ubiquitous): The autheo service shall return the same error code and message "Invalid email or password." for a login with an unknown email, an inactive account or a wrong password.
