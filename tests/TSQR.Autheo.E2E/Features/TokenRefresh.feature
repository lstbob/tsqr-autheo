@e2e
Feature: Token refresh
  A signed-in user exchanges a refresh token for a new token pair. A refresh token works one time.

  @api @REQ-6 @REQ-7
  Scenario: A refresh token gives a new token pair and a used token is rejected
    Given I hold a refresh token of the admin
    When I refresh the session with my refresh token
    Then the response status is 200
    And the response JSON has "accessToken"
    And the response JSON has "refreshToken"
    And the new refresh token differs from the old one
    When I refresh the session with the refresh token that I used before
    Then the response status is 400
    And the response JSON does not have "accessToken"
    And the response JSON does not have "refreshToken"

  @api @REQ-8
  Scenario: An unknown refresh token is rejected
    When I send a POST request to "/api/auth/refresh" with body:
      """
      { "refreshToken": "e2e-unknown-refresh-token" }
      """
    Then the response status is 400
    And the response JSON has "message"
