@e2e
Feature: Service credentials
  Only the gateway can call the internal endpoint of autheo.

  @api
  Scenario: The gateway does not expose the token exchange
    When I send a POST request to "/internal/auth/exchange" with body:
      """
      { "audience": "tsqr-autheo" }
      """
    Then the answer does not come from the token exchange
