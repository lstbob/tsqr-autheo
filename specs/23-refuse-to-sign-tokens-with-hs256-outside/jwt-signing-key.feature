Feature: Signing key policy for access tokens
  Autheo signs access tokens with an RSA private key.
  The shared symmetric key is allowed only on a developer machine.

  @unit @REQ-1
  Scenario Outline: Autheo does not start without an RSA private key outside Development
    Given the host environment is "<environment>"
    And only a symmetric signing key of 40 characters is configured
    When autheo starts
    Then autheo does not start
    And the startup error says that an RSA private key is required outside Development

    Examples:
      | environment |
      | Production  |
      | Staging     |
      | Testing     |

  @unit @REQ-2
  Scenario: Configuration cannot allow the symmetric key in Production
    Given the host environment is "Production"
    And only a symmetric signing key of 40 characters is configured
    And the configuration allows the symmetric signing key
    When autheo starts
    Then autheo does not start

  @unit @REQ-3
  Scenario: Autheo starts in Development with only a symmetric key
    Given the host environment is "Development"
    And only a symmetric signing key of 40 characters is configured
    When autheo starts
    Then autheo starts

  @unit @REQ-3
  Scenario: The JWT configuration accepts the symmetric key when symmetric signing is allowed
    Given symmetric signing is allowed
    And only a symmetric signing key of 40 characters is configured
    When the JWT configuration is validated
    Then the JWT configuration is valid

  @unit @REQ-4
  Scenario: The JWT configuration rejects the symmetric key when symmetric signing is not allowed
    Given symmetric signing is not allowed
    And only a symmetric signing key of 40 characters is configured
    When the JWT configuration is validated
    Then the JWT configuration is not valid
    And the error says that an RSA private key is required outside Development

  @unit @REQ-4
  Scenario: The token service refuses to sign with a symmetric key that is not allowed
    Given symmetric signing is not allowed
    And only a symmetric signing key of 40 characters is configured
    When the token service is created
    Then the token service is not created

  @unit @REQ-5
  Scenario: An RSA private key is valid when symmetric signing is not allowed
    Given symmetric signing is not allowed
    And an RSA private key of 2048 bits is configured
    When the JWT configuration is validated
    Then the JWT configuration is valid
