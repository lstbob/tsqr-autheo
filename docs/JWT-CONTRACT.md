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
