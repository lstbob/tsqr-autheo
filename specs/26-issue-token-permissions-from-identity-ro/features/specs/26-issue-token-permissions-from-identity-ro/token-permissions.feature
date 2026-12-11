Feature: Token permissions come from the identity role grants of the active community
  Autheo puts into the access token only the permissions of the role grants
  that identity holds for the subject in the active community, plus the
  platform grants. It never falls back to the static role map.

  Background:
    Given a user "ana" with a valid password

  @unit @REQ-1
  Scenario: Autheo asks identity for the grants of the active community
    Given role grants are enabled
    And the active community of "ana" is 7
    When "ana" signs in
    Then autheo requests the grants of "ana" for community 7 from identity with the internal API key

  @unit @REQ-2 @REQ-5 @REQ-12
  Scenario: Two communities with different roles give different tokens
    Given role grants are enabled
    And identity grants "ana" the role "LocationCoordinator" with permission "tools.manage" in community 7
    And identity grants "ana" the role "Regular" with permission "reservations.self_service" in community 8
    When "ana" gets a token with active community 7
    And "ana" gets a token with active community 8
    Then the token for community 7 has the role "LocationCoordinator" and the permission "tools.manage"
    And the token for community 8 has the role "Regular" and no permission "tools.manage"
    And the user info role of each response equals the role claim of its token

  @unit @REQ-2
  Scenario: Platform grants add to the grants of the active community
    Given role grants are enabled
    And identity grants "ana" the role "Regular" with permission "reservations.self_service" in community 7
    And identity grants "ana" the platform role "Admin" with permission "platform.communities.manage"
    When "ana" gets a token with active community 7
    Then the token has exactly the permissions "platform.communities.manage" and "reservations.self_service"
    And the token has the role "Admin"

  @unit @REQ-3
  Scenario: A grant of another community does not reach the token
    Given role grants are enabled
    And identity returns for "ana" a grant with permission "tools.manage" in community 9
    When "ana" gets a token with active community 7
    Then the token has no permission "tools.manage"

  @unit @REQ-4
  Scenario: A platform permission from a community grant is blocked
    Given role grants are enabled
    And identity grants "ana" the role "LocationCoordinator" with permission "platform.communities.manage" in community 7
    When "ana" gets a token with active community 7
    Then the token has no permission "platform.communities.manage"

  @unit @REQ-5
  Scenario: A user without a known role gets the role Regular
    Given role grants are enabled
    And identity returns no grants for "ana" in community 7
    When "ana" gets a token with active community 7
    Then the token has the role "Regular"
    And the token has no permission claims

  @unit @REQ-6
  Scenario: Without an active community only platform grants apply
    Given role grants are enabled
    And "ana" has no active community
    And identity grants "ana" the platform role "Admin" with permission "platform.communities.manage"
    When "ana" signs in
    Then autheo requests the grants of "ana" without a community
    And the token has exactly the permission "platform.communities.manage"

  @unit @REQ-7 @REQ-9
  Scenario: Sign-in fails closed when identity is unavailable
    Given role grants are enabled
    And the active community of "ana" is 7
    And identity does not answer
    When "ana" signs in
    Then the sign-in fails with HTTP 503 and the error code "identity_unavailable"
    And no token is issued from the static role map
    And no refresh token is stored for "ana"

  @unit @REQ-7 @REQ-8
  Scenario: Refresh fails closed and keeps the old refresh token
    Given role grants are enabled
    And "ana" holds an active refresh token
    And identity does not answer
    When "ana" refreshes the token
    Then the refresh fails with HTTP 503 and the error code "identity_unavailable"
    And the refresh token of "ana" is still active

  @unit @REQ-10
  Scenario: A permission removed in identity is absent from the next token
    Given role grants are enabled
    And identity grants "ana" the role "LocationCoordinator" with permission "tools.manage" in community 7
    And "ana" signed in with active community 7
    When identity removes the permission "tools.manage" from the grant
    And "ana" refreshes the token
    Then the new token has no permission "tools.manage"

  @unit @REQ-11
  Scenario: With role grants disabled the legacy role map still applies
    Given role grants are disabled
    And "ana" has the stored role "LocationCoordinator"
    When "ana" signs in
    Then the token has the role "LocationCoordinator"
    And the token has the permissions of "LocationCoordinator" in the static role map
    And autheo does not call identity
