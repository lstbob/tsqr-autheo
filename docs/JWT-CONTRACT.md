# JWT Identity Contract

`tsqr-autheo` is the only issuer of access tokens. Access tokens are signed with
RS256. Autheo holds the RSA private key; every other service validates with the
matching public key, issuer (`tsqr-autheo`), and audience (`tsqr-services`).

The signing key id is published in the JWT `kid` header. Verifiers accept a
token only when its `kid` matches one of the public keys in their configured key
ring; a missing or unknown `kid` is rejected. The key ring lets the outgoing key
keep validating while autheo switches to a new active signing key. The legacy
shared symmetric key remains supported during the rollout window, but it is
removed from verifier configuration once all services are on RS256.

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
