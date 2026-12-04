@e2e
Feature: Credential policy through the API
  The credential policy is visible at the HTTP endpoints of autheo.

  @api @REQ-4
  Scenario: Registration with a short password is rejected
    Given a new user with a unique email
    And the new user has the password "Short-Pass1"
    When I register the new user
    Then the response status is 400
    And the response JSON "message" is "Password must be at least 12 characters."

  @api @REQ-6
  Scenario: Registration with a common password is rejected
    Given a new user with a unique email
    And the new user has the password "password1234"
    When I register the new user
    Then the response status is 400
    And the response JSON "message" is "Password is too common. Choose a different password."

  @api @REQ-13
  Scenario: A password change signs out the old session
    Given a new user with a unique email
    And the new user is registered
    And I sign in as the new user
    When I change the password of the new user to "Changed-Passw0rd-42"
    Then the response status is 200
    And the refresh token from the sign-in is rejected with status 400
