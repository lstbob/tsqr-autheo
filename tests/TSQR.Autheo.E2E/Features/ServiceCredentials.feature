@e2e
Feature: Service credentials
  Only the gateway and identity can call the internal endpoints of autheo, each with its own credential.

  @api
  Scenario: The gateway does not expose the token exchange
    When I send a POST request to "/internal/auth/exchange" with body:
      """
      { "audience": "tsqr-autheo" }
      """
    Then the answer does not come from the token exchange
