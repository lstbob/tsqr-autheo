# Requirements

- REQ-1 (complex): While role grants are enabled, when autheo issues an access token at login or refresh, the autheo service shall request the grants of the subject for the active community from identity at GET internal/users/{sub}/grants?communityId={id} with the X-Internal-Api-Key header.
- REQ-2 (state): While role grants are enabled, the autheo service shall set the permission claims of an access token to the union of the permissions of the platform grants and of the grants of the active community that identity returns.
- REQ-3 (unwanted): If identity returns a grant for a community other than the active community, then the autheo service shall ignore that grant.
- REQ-4 (unwanted): If a grant of a community carries a permission with the prefix platform., then the autheo service shall leave that permission out of the access token.
- REQ-5 (state): While role grants are enabled, the autheo service shall set the role claim to the highest-ranked role of the accepted grants in the order Admin, LocationCoordinator, Repairman, Regular, or to Regular when no accepted grant has a known role.
- REQ-6 (unwanted): If the active community is unknown, then the autheo service shall request and apply only the platform grants.
- REQ-7 (unwanted): If identity does not return the grants during a login or refresh, then the autheo service shall answer with HTTP 503 and the error code identity_unavailable without a fallback to the static role map.
- REQ-8 (unwanted): If identity does not return the grants during a refresh, then the autheo service shall keep the presented refresh token valid.
- REQ-9 (unwanted): If identity does not return the grants during a login, then the autheo service shall store no refresh token.
- REQ-10 (event): When a permission is removed from a role grant in identity, the autheo service shall leave that permission out of the next access token that it issues for that subject.
- REQ-11 (state): While role grants are disabled, the autheo service shall issue the role and permission claims from the static role map of the user role.
- REQ-12 (ubiquitous): The autheo service shall return in the user info of a login or refresh response the same role as in the role claim of the access token.
