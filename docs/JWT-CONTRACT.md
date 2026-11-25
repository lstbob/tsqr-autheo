# JWT Identity Contract

`tsqr-autheo` is the only issuer of access tokens. Access tokens are signed with
RS256. Autheo holds the RSA private key; every other service validates with the
matching public key, issuer (`tsqr-autheo`), and audience (`tsqr-services`).

The signing key id is published in the JWT `kid` header. Verifiers must only
accept tokens whose `kid` matches the configured active key. The legacy shared
symmetric key remains supported during the rollout window, but it is removed
from verifier configuration once all services are on RS256.

## Signing configuration

| Service | Configuration |
|---|---|
| `tsqr-autheo` | `Jwt__PrivateKeyBase64` (base64-encoded PKCS#8 PEM) or `Jwt__PrivateKeyPath`, plus `Jwt__KeyId` |
| all verifiers | `Jwt__PublicKeyBase64` (base64-encoded SPKI PEM) or `Jwt__PublicKeyPath`, plus `Jwt__KeyId` |

The private key must never be mounted into a verifier. RSA keys must be at least
2048 bits. Base64 values are the base64 encoding of the PEM text, not DER:

```sh
openssl genpkey -algorithm RSA -pkeyopt rsa_keygen_bits:2048 -out jwt-private.pem
openssl rsa -in jwt-private.pem -pubout -out jwt-public.pem
base64 -w0 jwt-private.pem > jwt-private.b64
base64 -w0 jwt-public.pem > jwt-public.b64
```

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
| `role` / `ClaimTypes.Role` | yes | One of `Regular`, `Repairman`, `LocationCoordinator`, `Admin`. |
| `community_id` | no | Active community for an authenticated member. Omitted when the subject is not linked to a tool-library member. |
| `jti` | yes | Unique token id. |
| `iss`, `aud`, `exp` | yes | Standard JWT issuer/audience/expiry claims. |

## Community claim

`tsqr-autheo` resolves `community_id` at login and refresh by calling the
tool-library's internal `GET /internal/members/community?subject={sub}`
endpoint. The tool library is the source of truth: it joins
`MemberAccounts.AuthSubject` to `Members.CommunityId`.

The lookup is authenticated with the shared `X-Internal-Api-Key` header and is
not exposed through the public gateway. If the lookup fails or the subject is
not linked to a member, the token is still issued without `community_id`;
tenant-scoped services must reject such tokens with `403` rather than falling
back to a default community.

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
