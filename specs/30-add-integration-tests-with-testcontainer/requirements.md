# Requirements

- REQ-1 (ubiquitous): The Autheo integration test suite shall live in the project TSQR.Autheo.IntegrationTests so that the filter FullyQualifiedName~Integration selects every test and the filter FullyQualifiedName!~Integration selects none of them.
- REQ-2 (ubiquitous): The Autheo integration test suite shall start the autheo WebApi in memory with WebApplicationFactory against a PostgreSQL 16 container from Testcontainers.
- REQ-3 (event): When the Autheo integration test suite starts, the Autheo integration test suite shall apply the autheo init scripts from tsqr-deploy/infra in file-name order.
- REQ-4 (event): When the Autheo integration test suite applies the autheo init scripts a second time, the Autheo integration test suite shall observe no error.
- REQ-5 (event): When a registration request succeeds, the Autheo integration test suite shall find a Users row with role Regular and a hashed password.
- REQ-6 (event): When a login request succeeds, the Autheo integration test suite shall find a RefreshTokens row for the user.
- REQ-7 (event): When a revoked refresh token is offered again, the Autheo integration test suite shall observe HTTP 400 and a revoked descendant token with RevokedReasonIsReuse set.
- REQ-8 (event): When a password reset completes, the Autheo integration test suite shall find only the token hash in PasswordResetTokens, the token marked used and a successful login with the new password.
- REQ-9 (unwanted): If the Users row changes after the handler reads it, then the Autheo integration test suite shall observe HTTP 409 with the problem entity Users and the first change kept in the row.
- REQ-10 (unwanted): If a request to an authorised endpoint has no token, a token with the wrong audience or a token signed with a different key, then the Autheo integration test suite shall observe HTTP 401.
- REQ-11 (unwanted): If a change-email request has a valid user token but no valid X-Internal-Api-Key header, then the Autheo integration test suite shall observe HTTP 403.
- REQ-12 (state): While the community resolver returns no community, the Autheo integration test suite shall observe an access token without the community_id claim.
- REQ-13 (event): When the Autheo integration test suite calls GET /api/auth/me with the access token from a successful login, the Autheo integration test suite shall receive the user.
- REQ-14 (unwanted): If the Autheo integration test suite cannot find the autheo init scripts, then the Autheo integration test suite shall fail with a message that names the missing directory.
