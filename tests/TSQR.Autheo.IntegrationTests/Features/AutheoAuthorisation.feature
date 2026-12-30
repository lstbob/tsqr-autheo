Feature: Autheo authentication and service credential checks

  @api @REQ-10
  Scenario Outline: A bad token is rejected on a protected endpoint
    Given a request to GET /api/auth/me with <token>
    When the WebApi handles the request
    Then the answer is HTTP 401

    Examples:
      | token                                  |
      | no token                               |
      | a token with the audience tsqr-gateway |
      | a token signed with a different key    |

  @api
  Scenario: The email change endpoint does not exist
    Given a user with a valid user token
    When the user calls POST /api/auth/change-email with the credential of the gateway
    Then the answer is HTTP 404

  @api
  Scenario Outline: The token exchange needs a service credential
    Given a signed-in user
    When a caller with <credential> asks for a token for <audience>
    Then the answer is HTTP <status>

    Examples:
      | credential                     | audience      | status |
      | the credential of the gateway  | tsqr-autheo   | 200    |
      | the credential of the gateway  | tsqr-tool-lib | 200    |
      | no credential                  | tsqr-autheo   | 403    |
      | a wrong credential             | tsqr-autheo   | 403    |
      | the retired X-Internal-Api-Key | tsqr-autheo   | 403    |
