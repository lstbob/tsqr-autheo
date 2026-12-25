@e2e
Feature: Forgot password
  A user asks for a password reset. The answer is the same for a known and an unknown email.

  @api @REQ-12
  Scenario: A known email gets the success answer
    When I request a password reset for the admin
    Then the response status is 200

  @api @REQ-13
  Scenario: An unknown email gets the same success answer
    When I send a POST request to "/api/auth/forgot-password" with body:
      """
      { "email": "nobody-e2e-unknown@townssquare.local" }
      """
    Then the response status is 200

  @api
  Scenario: The link in the email sets a new password once
    Given a new user with a unique email
    And the new user is registered
    When I request a password reset for the new user
    Then the response status is 200
    When I open the reset link in the email
    And I set the new password "Emailed-Pass-456!" with the link
    Then the response status is 200
    When I sign in as the new user
    Then the response status is 200
    When I set the new password "Another-Pass-789!" with the link
    Then the response status is 400
