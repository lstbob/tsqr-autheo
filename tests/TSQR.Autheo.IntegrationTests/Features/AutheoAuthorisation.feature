Feature: Autheo authentication and internal-key checks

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

  @api @REQ-11
  Scenario Outline: change-email needs the internal API key
    Given a user with a valid user token
    When the user calls POST /api/auth/change-email with <key>
    Then the answer is HTTP 403

    Examples:
      | key                        |
      | no X-Internal-Api-Key      |
      | a wrong X-Internal-Api-Key |
