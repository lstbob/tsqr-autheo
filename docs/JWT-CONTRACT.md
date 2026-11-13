# JWT Identity Contract

`tsqr-autheo` is the only issuer of access tokens. All TSQR services validate
tokens with the same symmetric key, issuer (`tsqr-autheo`), and audience
(`tsqr-services`).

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
| `jti` | yes | Unique token id. |
| `iss`, `aud`, `exp` | yes | Standard JWT issuer/audience/expiry claims. |

## Retired `mbr` claim

The old `mbr` claim has been removed. It was never consumed, its value type did
not match the `int` member IDs in downstream services, and the empty-string
fallback made it look populated when it was not.

Do not emit or read `mbr`. Service authorization should use `sub` and map the
authenticated user to its domain entity server-side.

The contract test is
`tests/TSQR.Autheo.Tests/JwtTokenContractTests.cs`.
