@e2e
Feature: Sign-in
  A user signs in with an email and a password and gets tokens.

  @api @REQ-2 @REQ-3
  Scenario: The admin signs in and gets tokens signed with a published key
    When I sign in as the admin
    Then the response status is 200
    And the response JSON has "accessToken"
    And the response JSON has "refreshToken"
    And the response JSON "user.role" is "Admin"
    And the access token is signed with "RS256"
    And the access token key id is published at the JWKS endpoint

  @api @REQ-5
  Scenario: Sign-in with a wrong password is rejected
    When I sign in as the admin with a wrong password
    Then the response status is 400
    And the response JSON has "message"
    And the response JSON does not have "accessToken"
    And the response JSON does not have "refreshToken"
