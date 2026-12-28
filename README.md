# TSQR Autheo

Authentication / authorization microservice for the TownsSquare platform.

## Stack

- .NET 10 ASP.NET Core Web API
- Custom JWT issuance (RS256, issuer `tsqr-autheo`; user tokens use `aud=tsqr-gateway`, exchanged service tokens use `aud=tsqr-<service>`)
- Password hashing: Pbkdf2 (HMACSHA256, 100k iterations, 16-byte salt, 32-byte hash)
- Persistence: Dapper + Npgsql against a dedicated `tsqr_autheo` PostgreSQL database
- Refresh tokens: 32-byte random, stored as SHA256 hash, single-use rotation guarded by a conditional parent update, family-revocation on reuse (with the reuse reason and original audit fields preserved), 7-day sliding rotation

## Roles

The JWT `role` claim carries one of: `Regular`, `Repairman`, `LocationCoordinator`, `Admin`. These map to `TSQR.ToolLibrary`'s `MembershipType` enum names so tool-lib's `[Authorize(Roles=...)]` policies accept the same tokens.

The cross-service identity contract is documented in
[docs/JWT-CONTRACT.md](docs/JWT-CONTRACT.md). `sub` is the canonical user
identity; the retired `mbr` claim is not emitted or consumed.

## Endpoints

All under `/api/auth`:

| Method | Route                | Auth             | Purpose                                              |
|--------|----------------------|------------------|------------------------------------------------------|
| POST   | `/register`          | AllowAnonymous    | Take a name and an email, and send a link to set the password. The answer is the same for a known address. |
| POST   | `/login`             | AllowAnonymous    | Email/password -> access + refresh token pair.      |
| POST   | `/refresh`           | AllowAnonymous    | Rotate refresh token, return new access token.      |
| POST   | `/revoke`            | Authenticated     | Revoke a refresh token chain.                        |
| GET    | `/me`                | Authenticated     | Return user info from the bearer token.              |
| POST   | `/change-password`   | Authenticated     | Change own password using current password.         |
| POST   | `/change-email`      | Internal service  | Verified email change from the identity service.     |
| POST   | `/forgot-password`   | AllowAnonymous    | Send a reset link, or a new registration link to an unconfirmed user. Always returns 200. |
| POST   | `/reset-password`    | AllowAnonymous    | Consume a link token, set the password and confirm the email. |
| GET    | `/health`            | AllowAnonymous    | Liveness/readiness probe for compose healthchecks. |

There is also an internal, non-`/api` endpoint:

| Method | Route | Auth | Purpose |
|--------|-------|------|---------|
| POST | `/internal/auth/exchange` | Internal key + source token | Exchange a user or identity service token for a short-lived token scoped to a downstream service audience. |

## Configuration

Environment variables:

| Var | Notes |
|---|---|
| `ConnectionStrings__DefaultConnection` | Npgsql conn string to the `tsqr_autheo` DB |
| `Jwt__PrivateKeyBase64` / `Jwt__PrivateKeyPath` | RSA private key used to sign tokens (autheo only) |
| `Jwt__PublicKeyBase64` / `Jwt__PublicKeys` | Public key or key ring for validation and JWKS |
| `Jwt__Issuer` | Optional override (`tsqr-autheo` default) |
| `Jwt__Audience` | Autheo's own API audience (`tsqr-autheo`) |
| `Jwt__UserAudience` | User token audience validated by the gateway (`tsqr-gateway`) |
| `Jwt__ServiceAudiences` | Semicolon-separated audiences the gateway may exchange for |
| `Jwt__ExchangeSourceAudiences` | Audiences accepted by `/internal/auth/exchange` (`tsqr-gateway;tsqr-identity`) |
| `Jwt__ServiceTokenExpirationMinutes` | Exchanged service-token lifetime (default `5`) |
| `RateLimiting__Login__PermitLimit` | Login requests allowed per window per client address (default `5`), must be greater than 0 |
| `RateLimiting__Login__WindowSeconds` | Login window length in seconds (default `60`), must be greater than 0 |
| `RateLimiting__ForgotPassword__PermitLimit` | Forgot-password requests allowed per window per client address (default `3`), must be greater than 0 |
| `RateLimiting__ForgotPassword__WindowSeconds` | Forgot-password window length in seconds (default `60`), must be greater than 0 |
| `RateLimiting__Register__PermitLimit` | Register requests allowed per window per client address (default `5`), must be greater than 0 |
| `RateLimiting__Register__WindowSeconds` | Register window length in seconds (default `3600`), must be greater than 0 |
| `ServiceCredentials__Gateway` | Credential of the gateway. It opens `/internal/auth/exchange` for every service audience. The gateway sends it as `X-Service-Credential` |
| `ServiceCredentials__Identity` | Credential of identity. It opens `/change-email`, and `/internal/auth/exchange` for autheo's own audience only. It must differ from the gateway credential, or autheo does not start |
| `Identity__UseRoleGrants` | Reads the role grants from identity when `true` (default `false`) |
| `Identity__BaseUrl` | Base URL of identity. Must be an absolute HTTP or HTTPS URL when `Identity__UseRoleGrants` is `true`, or autheo does not start |
| `Identity__InternalApiKey` | Key that autheo sends to identity for role grants. Used only when `Identity__UseRoleGrants` is `true` |
| `Email__PasswordResetUrl` | Base URL used in the password-reset link and the registration link (e.g. `http://localhost:3000/reset-password`) |
| `Email__LogResetToken` | Local-dev only: log the password-reset and registration links when no SMTP server is configured. Autheo does not start in Production when it is `true` |
| `Email__SmtpHost` | SMTP host; when set, messages are delivered by email instead of the local logger. Without it, nobody can finish a registration |
| `Email__SmtpPort` / `Email__SmtpUseSsl` | SMTP port (default `587`, from 1 to 65535) and TLS toggle |
| `Email__SmtpUserName` / `Email__SmtpPassword` | Optional SMTP credentials |
| `Email__FromAddress` / `Email__FromName` | Optional sender identity |

## AccountConfirmed

Setting the first password publishes `AccountConfirmed` (user id, email and full name) through the outbox.
To send it for the existing users, start with `AccountConfirmedBackfill__Enabled=true`, wait for
the log line and for the outbox to drain, then remove the flag. Run
`scripts/compare-confirmed-emails.sh` (needs `AUTHEO_DATABASE_URL` and `IDENTITY_DATABASE_URL`);
the next step starts only when it exits 0. Leave the passwords out of the URLs and set
`AUTHEO_DATABASE_PASSWORD` and `IDENTITY_DATABASE_PASSWORD` (or use `~/.pgpass`), so they stay out of the process list. See `docs/JWT-CONTRACT.md`.

## Seeded admin

An admin user is seeded by `tsqr-deploy/infra/03-autheo.sql`:

- Email: `admin@townssquare.local`
- Password: `ChangeMe!123`
- Role: `Admin`

Rotate the password after first login via `POST /api/auth/change-password`.

## Local dev

```bash
dotnet build
ASPNETCORE_ENVIRONMENT=Development \
  ConnectionStrings__DefaultConnection='Host=localhost;Port=5432;Database=tsqr_autheo;Username=tsqr;Password=...' \
  Jwt__PrivateKeyBase64="$(base64 -w0 jwt-private.pem)" \
  Jwt__PublicKeyBase64="$(base64 -w0 jwt-public.pem)" \
  ServiceCredentials__Gateway='<gateway-credential>' \
  ServiceCredentials__Identity='<identity-credential>' \
  Email__LogResetToken='true' \
  dotnet run --project src/TSQR.Autheo.WebApi
```

OpenAPI is served at `/openapi/v1.json` (or the interactive UI at `/openapi` in dev) when `ASPNETCORE_ENVIRONMENT=Development`.

## Integration tests

The integration tests start the WebApi in memory against a real PostgreSQL 16 container (Testcontainers).

1. Make sure Docker runs.
2. The tests apply the autheo init scripts in `tests/TSQR.Autheo.IntegrationTests/Sql/`, which are copies of the autheo scripts in `tsqr-deploy/infra`. If you change a script in `tsqr-deploy`, copy it here too. To use another folder, set the variable `TSQR_DEPLOY_INFRA_DIR`.
3. Run the integration tests: `dotnet test --filter "FullyQualifiedName~Integration"`.
4. Run only the unit tests: `dotnet test --filter "FullyQualifiedName!~Integration&Category!=e2e"`. The filter leaves out the e2e tests, which need a running stack and the variable `TSQR_BASE_URL`.

## Library

The service consumes `TSQR.Common` (shared `Result<T>`, `Error`, `IInteractor<TCommand,TResult>`) from the GitHub Packages feed. A `GITHUB_PACKAGES_TOKEN` is required for the NuGet restore consumed by both local development and the Docker build.