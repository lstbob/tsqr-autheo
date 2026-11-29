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
