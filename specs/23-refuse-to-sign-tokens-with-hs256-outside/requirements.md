# Requirements

- REQ-1 (unwanted): If the host environment is not Development and no RSA private key is configured, then the Autheo service shall refuse to start.
- REQ-2 (unwanted): If the host environment is not Development and the configuration sets Jwt:AllowSymmetricKey to true, then the Autheo service shall ignore that setting and refuse HS256 signing.
- REQ-3 (state): While the host environment is Development and no RSA private key is configured, the Autheo service shall sign access tokens with HS256 and a Jwt:Key of at least 32 characters.
- REQ-4 (unwanted): If symmetric signing is not allowed and only a symmetric key is configured, then the Autheo service shall reject the JWT configuration with a message that says an RSA private key is required outside Development.
- REQ-5 (event): When an RSA private key is configured, the Autheo service shall sign access tokens with RS256 in every host environment.
