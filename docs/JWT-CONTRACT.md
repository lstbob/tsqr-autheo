# JWT Identity Contract

`tsqr-autheo` is the only issuer of access tokens. Access tokens are signed with
RS256. Autheo holds the RSA private key; every other service validates with the
matching public key, issuer (`tsqr-autheo`), and the audience expected by that
service.

The signing key id is published in the JWT `kid` header. Verifiers accept a
token only when its `kid` matches one of the public keys in their configured key
ring; a missing or unknown `kid` is rejected. The key ring lets the outgoing key
keep validating while autheo switches to a new active signing key. Autheo signs
with the shared symmetric key (`Jwt:Key`, HS256) only in the Development
environment. In every other environment autheo does not start without an RSA
private key. Verifiers keep the symmetric key only until all services are on
RS256.

## Audiences and token exchange

There are two token classes:

| Token | Issued to | `aud` | `token_use` | Lifetime |
|---|---|---|---|---|
| User access token | API clients after login/refresh | `tsqr-gateway` | `user` | 15 minutes |
| Service access token | Exchanged by an internal caller | `tsqr-autheo`, `tsqr-tool-lib`, `tsqr-support`, `tsqr-identity`, `tsqr-soup-kitchen`, `tsqr-communities`, or `tsqr-learning` | `service` | 5 minutes by default, never longer than the source token |

Only the gateway validates user tokens. Every downstream service validates only
its own service audience. A token minted for one service is rejected by a
different service; the contract test for this is
`Rs256Token_ForServiceA_IsRejectedByServiceB` in `tsqr-common`.

The gateway performs the exchange for protected YARP routes:

1. Validate the incoming user token with `aud=tsqr-gateway`.
2. Call `POST /internal/auth/exchange` on autheo with the user token and the
   gateway's own credential in `X-Service-Credential`.
3. Request `aud=tsqr-{clusterId}` (for example, `tsqr-tool-lib`).
4. Forward the short-lived service token downstream and cache it until shortly
   before expiry.

The BFF controller uses the same exchange for each downstream service it calls
directly. If an exchange fails, the gateway fails closed and does not forward the
user token to a service that expects a different audience.

The exchange endpoint is outside `/api` so no gateway catch-all route can expose
it. It accepts source tokens with an audience listed in
`Jwt:ExchangeSourceAudiences` (`tsqr-gateway` and `tsqr-identity` by default).
Identity uses the endpoint for its email-change flow: the identity service
receives an `aud=tsqr-identity` token, exchanges it for `aud=tsqr-autheo`, and
calls autheo's internal change-email endpoint. The exchanged token preserves
`sub` and the caller's claims.

Each calling service has its own credential, and autheo gives each one only the
access that it needs. A missing or wrong credential gets a 403.

| Caller | Token exchange | Email change |
|---|---|---|
| gateway | every service audience | no |
| identity | `tsqr-autheo` only | yes |

## Configuration

| Service | Configuration |
|---|---|
| `tsqr-autheo` | `Jwt:Audience=tsqr-autheo`, `Jwt:UserAudience=tsqr-gateway`, `Jwt:ServiceAudiences=<semicolon-separated list>`, `Jwt:ExchangeSourceAudiences=tsqr-gateway;tsqr-identity`, `Jwt:ServiceTokenExpirationMinutes=5`; plus `Jwt:PrivateKeyBase64` (base64-encoded PKCS#8 PEM) or `Jwt:PrivateKeyPath` and `Jwt:KeyId`; `Jwt:PublicKeys` should list the active key and any rotation key; `ServiceCredentials:Gateway` and `ServiceCredentials:Identity` |
| `tsqr-gateway` | `Jwt:Audience=tsqr-gateway`, `Autheo:ServiceCredential=<gateway credential>`; `Jwt:PublicKeys` or the single public-key settings |
| every other service | `Jwt:Audience=tsqr-<service>`; `Jwt:PublicKeys` (recommended during rotation) or `Jwt:PublicKeyBase64`/`Jwt:PublicKeyPath` with `Jwt:KeyId` |

## Signing configuration

| Service | Configuration |
|---|---|
| `tsqr-autheo` | `Jwt__PrivateKeyBase64` (base64-encoded PKCS#8 PEM) or `Jwt__PrivateKeyPath`, plus `Jwt__KeyId`; `Jwt__PublicKeys` should list the active key and any rotation key |
| all verifiers | `Jwt__PublicKeys` (recommended during rotation) or `Jwt__PublicKeyBase64`/`Jwt__PublicKeyPath` with `Jwt__KeyId` |

`Jwt__PublicKeys` is a semicolon-separated list of `kid=base64Pem` entries. The
value after `=` is the base64 encoding of the SPKI PEM text, not DER:

```sh
# v1 and v2 public keys, both trusted during rotation
JWT_PUBLIC_KEYS="tsqr-autheo-v1=$(cat jwt-v1-public.b64);tsqr-autheo-v2=$(cat jwt-v2-public.b64)"
```

Autheo requires the active `Jwt__KeyId` to be present in `Jwt__PublicKeys` and
requires that public key to match the private key. If the single
`Jwt__PublicKeyBase64` is also set, it must describe the active key. The key ring
takes precedence over the single-key settings.

The private key must never be mounted into a verifier. RSA keys must be at least
2048 bits. Base64 values are the base64 encoding of the PEM text, not DER:

```sh
openssl genpkey -algorithm RSA -pkeyopt rsa_keygen_bits:2048 -out jwt-private.pem
openssl rsa -in jwt-private.pem -pubout -out jwt-public.pem
base64 -w0 jwt-private.pem > jwt-private.b64
base64 -w0 jwt-public.pem > jwt-public.b64
```

## JWKS

Autheo publishes every public key in the ring at:

```text
GET /.well-known/jwks.json
```

The gateway proxies this public endpoint. The response is a standard JWK set:

```json
{
  "keys": [
    {
      "kty": "RSA",
      "use": "sig",
      "kid": "tsqr-autheo-v1",
      "alg": "RS256",
      "n": "...",
      "e": "AQAB"
    }
  ]
}
```

Clients may use the document to verify access tokens, but the suite services
validate locally from `Jwt__PublicKeys` rather than fetching JWKS per request.

## Key rotation

1. Generate a new RSA key pair and base64-encode both PEM files.
2. Add the new public key to `JWT_PUBLIC_KEYS` on every service, keeping the old
   one. Deploy the verifiers first so they already trust both keys.
3. Change autheo's `JWT_PRIVATE_KEY_BASE64` and `JWT_KEY_ID` to the new pair, set
   `JWT_PUBLIC_KEY_BASE64` to the new public key, and keep both keys in
   `JWT_PUBLIC_KEYS`. Deploy autheo.
4. Confirm new tokens carry the new `kid` and that tokens issued just before the
   switch still validate. `/.well-known/jwks.json` lists both keys.
5. After the access-token lifetime has passed, remove the old key from
   `JWT_PUBLIC_KEYS` and deploy the verifiers and autheo again.

## Canonical identity

The canonical cross-service identity is the standard `sub` claim: a UUID string
for the authenticated user. Services must treat `sub` (or the equivalent
`ClaimTypes.NameIdentifier`) as the caller's identity.

For cross-service authorization, `MemberId == User.Id == Sub`. The `int` member
IDs used inside `tsqr-tool-lib` and `tsqr-soup-kitchen` are domain-local
identifiers. They are not auth identities and must not be assumed to match
`sub`.

## Claims

| Claim | Required | Meaning |
|---|---|---|
| `sub` | yes | Authenticated user UUID. The canonical identity. |
| `email` | yes | Login email address. |
| `name` | yes | Display name. |
| `role` / `ClaimTypes.Role` | yes | The highest-ranked granted role: one of `Regular`, `Repairman`, `LocationCoordinator`, `Admin`. |
| `permission` | no | One claim for each permission. See Permission claims. |
| `community_id` | no | Active community for an authenticated member. Omitted when the subject has no active membership in autheo's community membership projection. |
| `jti` | yes | Unique token id. |
| `token_use` | yes | `user` for gateway-facing access tokens, `service` for exchanged service tokens. |
| `iss`, `aud`, `exp` | yes | Standard JWT issuer/audience/expiry claims. `aud` is the gateway for user tokens and the specific service for service tokens. |

## Permission claims

When `Identity__UseRoleGrants` is `true`, autheo builds the `role` and `permission` claims from the role grants that identity holds for the subject. Autheo asks identity at login and at refresh.

Request: `GET {Identity__BaseUrl}/internal/users/{sub}/grants?communityId={id}` with the header `X-Internal-Api-Key`. Autheo omits the query when no active community exists.

Response 200:

```json
{ "grants": [ { "communityId": 7, "role": "Regular", "permissions": ["reservations.self_service"] },
              { "communityId": null, "role": "Admin", "permissions": ["platform.communities.manage"] } ] }
```

Identity includes the baseline `Regular` grant of the requested community.

Rules:

1. Autheo accepts a grant if `communityId` is `null` (platform grant) or equals the active community. It ignores all other grants.
2. Autheo drops each permission with the prefix `platform.` from a grant that has a `communityId`.
3. The `permission` claims are the distinct union of the permissions of the accepted grants.
4. The `role` claim is the accepted role with the highest rank: `Admin`, `LocationCoordinator`, `Repairman`, `Regular`. If no accepted grant has a known role, the value is `Regular`.
5. Without an active community, autheo applies only the platform grants.

If identity returns a non-2xx status, times out (3 seconds), cannot be reached, or returns an invalid body, login and refresh return HTTP 503 with the code `identity_unavailable`. Autheo does not use the static role map. At refresh, the presented refresh token stays valid. At login, autheo stores no refresh token.

When `Identity__UseRoleGrants` is `false` (the default), autheo takes the role from the stored user role and the permissions from the static role map. Turn the switch on only after identity serves the grants endpoint.

## Community claim

`tsqr-autheo` sets `community_id` at login and refresh from its own
`community_memberships` projection. The Communities events
`MemberJoinedCommunity` and `MemberLeftCommunity` keep the projection current;
processed event ids are kept in `processed_integration_events`, so a redelivered
event changes nothing. autheo does not call the tool library.

The consumer of `TSQR.Common.Messaging.RabbitMq` delivers the events. It runs
only when `RabbitMq:Host` is set (with `RabbitMq:User`, `RabbitMq:Password`
and, in the stack, `RabbitMq:DeclareTopology=false`); `RabbitMq:Consumer:ServiceName`
is `tsqr-autheo`. Each delivery checks the inbox once and commits the inbox row
and the projection change in one transaction. The broker must bind
`MemberJoinedCommunity` and `MemberLeftCommunity` to the queue of `tsqr-autheo`.
When the broker is down, autheo starts and signs users in, and the consumer start
repeats in the background with a growing delay (1 s up to 30 s).

Integration events that a command publishes are written to `OutboxMessages` in
the transaction of that command. The outbox publisher sends them to the exchange
`tsqr.integration-events`, polls every 5 s and stores the error and the attempt
count of a message that fails. It runs only when `RabbitMq:Host` is set; the
table is created by `tsqr-deploy/migrations/tsqr_autheo`.

### UserRegistered

autheo consumes `UserRegistered` from identity (payload `UserId`, `Email`, `FullName`;
no password). It creates an unconfirmed Regular account with the `UserId` of the event
and no usable password, and sends the registration link. The account and the link
expire 24 hours after the `OccurredOn` time of the event, not after the handling.
An event that is 24 hours old or older creates nothing. An existing account with the
`UserId`, or a confirmed or unexpired account with the email, also creates nothing.
An expired, unconfirmed registration with the email is replaced. The logs show the
`UserId` only. If the email cannot be sent, the handler throws, the account, the link
and the inbox row roll back, and the broker delivers again until the delivery limit and
then moves the event to the dead-letter queue. Registration happens in identity;
autheo has no registration endpoint.

### AccountConfirmed

autheo publishes `AccountConfirmed` (routing key and event name `AccountConfirmed`,
payload `UserId`, `Email`, `FullName`) when a user sets the first password with the
registration link. The outbox row is written in the transaction of the password;
a password reset by an already confirmed user publishes nothing. `Email` is
trimmed and lower-case. The `EventId` is derived from the user id and the email,
so the same pair is never queued twice, and a changed email is sent again.

For the existing users, start autheo once with `AccountConfirmedBackfill__Enabled=true`
(batch size `AccountConfirmedBackfill__BatchSize`, default 500). It queues one
event for each confirmed user, logs the count and can run again without harm.
Then run `scripts/compare-confirmed-emails.sh` with `AUTHEO_DATABASE_URL` and
`IDENTITY_DATABASE_URL`, with the passwords in `AUTHEO_DATABASE_PASSWORD` and
`IDENTITY_DATABASE_PASSWORD` rather than in the URLs. It prints the id of each confirmed user whose email in
identity's `user_profiles` is missing or different, and exits 1. The next step
starts only when it exits 0.

A subject with no active membership gets a token without `community_id`;
tenant-scoped services must reject such tokens with `403` rather than falling
back to a default community. When a subject has several active memberships, the
most recently joined one is used.

`scripts/backfill-community-memberships.sh` fills the projection once from the
tool library's `MemberAccounts` and `Members`. It can run again and never
overwrites rows that events have changed.

Do not trust a client-supplied community ID. Downstream services must derive the
active tenant from this signed claim (or an equivalent server-side lookup) and
must never default a missing claim to community `1`.

## Retired `mbr` claim

The old `mbr` claim has been removed. It was never consumed, its value type did
not match the `int` member IDs in downstream services, and the empty-string
fallback made it look populated when it was not.

Do not emit or read `mbr`. Service authorization should use `sub` and map the
authenticated user to its domain entity server-side.

The contract test is
`tests/TSQR.Autheo.Tests/JwtTokenContractTests.cs`.
