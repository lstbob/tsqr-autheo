# Requirements

- REQ-1 (event): When several sign-in requests with correct credentials for the same user are processed at the same time, the autheo service shall answer every request with HTTP 200 and a token pair.
- REQ-2 (event): When a sign-in succeeds, the autheo service shall store the sign-in time on the Users row without checking the row version.
- REQ-3 (event): When a sign-in succeeds, the autheo service shall leave every other Users column that another request has changed since the row was read unchanged, except PasswordHash and UpdatedAt on a password rehash.
- REQ-4 (event): When a successful sign-in needs a password rehash, the autheo service shall replace the stored hash only if the stored hash is still the hash that the sign-in verified.
- REQ-5 (unwanted): If a password change or an email change is based on a Users row version that another request has since changed, then the autheo service shall refuse the change with HTTP 409 and keep the first change.
- REQ-6 (event): When a sign-in fails, the autheo service shall count the failure toward the lockout of that email.
