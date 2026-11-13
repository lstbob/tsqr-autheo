# TSQR Autheo

Authentication / authorization microservice for the TownsSquare platform.

## Stack

- .NET 10 ASP.NET Core Web API
- Custom JWT issuance (symmetric HMAC-SHA256, issuer `tsqr-autheo`, audience `tsqr-services`)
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
| POST   | `/register`          | AllowAnonymous    | Self-register a `Regular` user. Returns user info.  |
| POST   | `/login`             | AllowAnonymous    | Email/password -> access + refresh token pair.      |
| POST   | `/refresh`           | AllowAnonymous    | Rotate refresh token, return new access token.      |
| POST   | `/revoke`            | Authenticated     | Revoke a refresh token chain.                        |
| GET    | `/me`                | Authenticated     | Return user info from the bearer token.              |
| POST   | `/change-password`   | Authenticated     | Change own password using current password.         |
| POST   | `/change-email`      | Internal service  | Verified email change from the identity service.     |
| POST   | `/forgot-password`   | AllowAnonymous    | Send a reset token out of band; always returns 200.  |
| POST   | `/reset-password`    | AllowAnonymous    | Consume a reset token and change the password.       |
| GET    | `/health`            | AllowAnonymous    | Liveness/readiness probe for compose healthchecks. |

## Configuration

Environment variables:

| Var | Notes |
|---|---|
| `ConnectionStrings__DefaultConnection` | Npgsql conn string to the `tsqr_autheo` DB |
| `Jwt__Key` | Symmetric HMAC key, >= 32 chars; **must be identical** across `tsqr-autheo`, `tsqr-tool-lib`, and `tsqr-gateway` |
| `Jwt__Issuer` | Optional override (`tsqr-autheo` default) |
| `Jwt__Audience` | Optional override (`tsqr-services` default) |
| `InternalApi__Key` | Shared service key required by `/change-email`; identity sends it as `X-Internal-Api-Key` |
| `Email__PasswordResetUrl` | Base URL used in the password-reset link (e.g. `http://localhost:3000/portal/reset-password`) |
| `Email__LogResetToken` | Local-dev only: log the raw reset token when no SMTP server is configured. Never enable in production |
| `Email__SmtpHost` | SMTP host; when set, reset messages are delivered by email instead of the local logger |
| `Email__SmtpPort` / `Email__SmtpUseSsl` | SMTP port (default `587`) and TLS toggle |
| `Email__SmtpUserName` / `Email__SmtpPassword` | Optional SMTP credentials |
| `Email__FromAddress` / `Email__FromName` | Optional sender identity |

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
  Jwt__Key='change-me-at-least-32-characters-long-please!!' \
  Email__LogResetToken='true' \
  dotnet run --project src/TSQR.Autheo.WebApi
```

OpenAPI is served at `/openapi/v1.json` (or the interactive UI at `/openapi` in dev) when `ASPNETCORE_ENVIRONMENT=Development`.

## Library

The service consumes `TSQR.Common` (shared `Result<T>`, `Error`, `IInteractor<TCommand,TResult>`) from the GitHub Packages feed. A `GITHUB_PACKAGES_TOKEN` is required for the NuGet restore consumed by both local development and the Docker build.