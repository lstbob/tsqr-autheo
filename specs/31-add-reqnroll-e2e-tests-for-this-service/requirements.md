# Requirements

- REQ-1 (event): When a client sends GET /api/auth/health through the gateway, the Autheo service shall respond with status 200.
- REQ-2 (event): When a registered user sends the correct email and password to POST /api/auth/login, the Autheo service shall respond with status 200, an access token, a refresh token and the user profile.
- REQ-3 (ubiquitous): The Autheo service shall sign each access token with RS256 and a key id that GET /.well-known/jwks.json publishes.
- REQ-4 (event): When a client sends GET /.well-known/jwks.json, the Autheo service shall respond with status 200 and a list of public RSA signing keys that each have a key id.
- REQ-5 (unwanted): If the password in a sign-in request is wrong, then the Autheo service shall respond with status 400 and no tokens.
- REQ-6 (event): When a client sends a valid refresh token to POST /api/auth/refresh, the Autheo service shall respond with status 200 and a new access token and a new refresh token.
- REQ-7 (unwanted): If a client sends a refresh token that the Autheo service already rotated, then the Autheo service shall respond with status 400.
- REQ-8 (unwanted): If a client sends an unknown refresh token, then the Autheo service shall respond with status 400.
- REQ-9 (event): When a client sends a new email, a valid password and a full name to POST /api/auth/register, the Autheo service shall respond with status 200 and a user with the role Regular.
- REQ-10 (event): When a registered user signs in with the email and password from the registration, the Autheo service shall respond with status 200 and an access token with the role claim Regular.
- REQ-11 (unwanted): If a registration request uses an email that is already registered, then the Autheo service shall respond with status 400.
- REQ-12 (event): When a client sends the email of a known user to POST /api/auth/forgot-password, the Autheo service shall respond with status 200.
- REQ-13 (unwanted): If the email in a forgot-password request is unknown, then the Autheo service shall respond with status 200, the same as for a known email.
