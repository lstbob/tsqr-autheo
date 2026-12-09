@e2e
Feature: Credential policy
  Passwords are stored with PBKDF2-HMAC-SHA256 at 600 000 iterations, must be
  at least 12 characters and not common, repeated login failures lock the
  email, a password change or reset ends every session, and a login with an
  unknown email costs the same work as any other login.

  @api @REQ-4
  Scenario: The reset endpoint rejects a short password
    When I send a password reset with any token and the new password "Short-pw-1"
    Then the response status is 400
    And the error message is "Password must be at least 12 characters."

  @api @REQ-12
  Scenario: Changing the password ends the old session
    Given a newly registered user who is signed in
    When the user changes the password to "Correct-Horse-42"
    And the user refreshes with the refresh token from before the change
    Then the response status is 400
