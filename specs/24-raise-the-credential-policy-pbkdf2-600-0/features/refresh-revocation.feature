Feature: Sign out every session when the password changes
  A password reset or a password change revokes every active refresh token of the user.

  @unit @REQ-12
  Scenario: A password reset revokes every refresh token of the user
    Given a user with 2 active refresh tokens
    And another user with 1 active refresh token
    And the user has a valid password reset token
    When the user resets the password with a valid new password
    Then both refresh tokens of the user are revoked
    And the refresh token of the other user stays active

  @unit @REQ-12
  Scenario: An expired reset token revokes nothing
    Given a user with 1 active refresh token
    And the user has an expired password reset token
    When the user resets the password with a valid new password
    Then the request is rejected
    And the refresh token of the user stays active

  @unit @REQ-13
  Scenario: A password change revokes every refresh token of the user
    Given a user with 2 active refresh tokens
    When the user changes the password with the correct current password and a valid new password
    Then both refresh tokens of the user are revoked

  @unit @REQ-14
  Scenario: A wrong current password revokes nothing
    Given a user with 1 active refresh token
    When the user changes the password with a wrong current password
    Then the request is rejected with "Current password is incorrect."
    And the refresh token of the user stays active
