Feature: Autheo account flows against a real database

  @api @REQ-5
  Scenario: Registration stores an unconfirmed regular user
    Given an email address that nobody uses
    When a person registers with that email address
    Then the Users table has an unconfirmed row for that email address with role Regular
    And the user cannot log in

  @api
  Scenario: The link in the registration email sets the first password
    Given a person who registered
    When the person sends the link token and a password
    Then the email address is confirmed
    And the stored password is a hash and not the clear password
    And the user can log in with the password

  @api
  Scenario: An unconfirmed registration holds the address for 24 hours
    Given a person who registered 25 hours ago and did not open the link
    When another person registers with that email address
    Then the Users table has a new row for that email address
    And the old link does not work

  @api @REQ-6
  Scenario: Login stores a refresh token
    Given a registered user
    When the user logs in with the right password
    Then the RefreshTokens table has a row for the user

  @api @REQ-13
  Scenario: The access token from login opens the profile
    Given a registered user who logged in
    When the user calls GET /api/auth/me with the access token
    Then the answer is the profile of the user

  @api @REQ-7
  Scenario: Reuse of a rotated refresh token is rejected
    Given a user who rotated a refresh token
    When the user offers the old refresh token again
    Then the answer is HTTP 400
    And the descendant refresh token is revoked with the reason reuse

  @api @REQ-8
  Scenario: A password reset request stores only the hash of the token
    Given a registered user
    When the user asks for a password reset
    Then the PasswordResetTokens table holds only the hash of the token
    And the raw token goes to the email sender

  @api @REQ-8
  Scenario: A password reset changes the password
    Given a registered user who asked for a password reset
    When the user sends the reset token and a new password
    Then the token is marked used
    And the user can log in with the new password

  @api @REQ-9
  Scenario: A stale row version gives a conflict
    Given a registered user
    And another connection changes the Users row after the handler reads it
    When the user logs in
    Then the answer is HTTP 409 with the problem entity Users
    And the change from the other connection stays in the row

  @api @REQ-12
  Scenario: Login without a community gives a token without community_id
    Given the community resolver returns no community
    When a registered user logs in
    Then the access token has no community_id claim
