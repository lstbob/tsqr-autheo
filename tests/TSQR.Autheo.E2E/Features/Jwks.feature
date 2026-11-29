@e2e
Feature: Signing keys
  The service publishes its public signing keys so that other services can check tokens.

  @api @REQ-4
  Scenario: The gateway serves the public signing keys
    When I send a GET request to "/.well-known/jwks.json"
    Then the response status is 200
    And every published key is an RSA signing key with a key id
