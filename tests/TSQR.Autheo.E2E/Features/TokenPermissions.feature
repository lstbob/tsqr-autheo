@e2e
Feature: Token permissions on the running stack
  The Docker stack runs autheo with role grants disabled, the default.
  Sign-in and refresh keep the legacy role and permissions, and the
  user info role equals the role claim of the access token.

  @api @REQ-11 @REQ-12
  Scenario: Sign-in with role grants disabled keeps the legacy role and permissions
    When I sign in as the admin
    Then the response status is 200
    And the response JSON "user.role" is "Admin"
    And the access token claim "role" is "Admin"
    And the access token claim "permission" is "users.manage"

  @api @REQ-11 @REQ-12
  Scenario: Refresh with role grants disabled keeps the legacy role and permissions
    Given I hold a refresh token of the admin
    When I refresh the session with my refresh token
    Then the response status is 200
    And the response JSON "user.role" is "Admin"
    And the access token claim "role" is "Admin"
    And the access token claim "permission" is "users.manage"
