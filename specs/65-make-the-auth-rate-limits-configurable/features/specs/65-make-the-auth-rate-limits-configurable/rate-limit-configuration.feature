Feature: Configurable auth rate limits
  The login, forgot-password and register rate limits are read from the
  RateLimiting configuration section and keep their current values as defaults.

  @unit @REQ-1
  Scenario: Login limit defaults to 5 per 60 seconds
    Given the RateLimiting section is missing from the configuration
    When the login rate limit is built
    Then the login limit is 5 requests per 60 seconds

  @unit @REQ-2
  Scenario: Forgot-password limit defaults to 3 per 60 seconds
    Given the RateLimiting section is missing from the configuration
    When the forgot-password rate limit is built
    Then the forgot-password limit is 3 requests per 60 seconds

  @unit @REQ-3
  Scenario: Register limit defaults to 5 per 3600 seconds
    Given the RateLimiting section is missing from the configuration
    When the register rate limit is built
    Then the register limit is 5 requests per 3600 seconds

  @unit @REQ-4
  Scenario Outline: Configured values replace the defaults
    Given the configuration sets RateLimiting:<policy>:PermitLimit to <limit> and RateLimiting:<policy>:WindowSeconds to <window>
    When the <policy> rate limit is built
    Then the <policy> limit is <limit> requests per <window> seconds

    Examples:
      | policy         | limit | window |
      | Login          | 50    | 30     |
      | ForgotPassword | 20    | 10     |
      | Register       | 100   | 600    |

  @unit @REQ-5
  Scenario Outline: A value that is not greater than zero stops the start-up
    Given the configuration sets <key> to <value>
    When the autheo service starts
    Then the start-up fails
    And the failure message names <key>

    Examples:
      | key                                     | value |
      | RateLimiting:Login:PermitLimit          | 0     |
      | RateLimiting:Login:WindowSeconds        | 0     |
      | RateLimiting:ForgotPassword:PermitLimit | 0     |
      | RateLimiting:ForgotPassword:WindowSeconds | 0   |
      | RateLimiting:Register:PermitLimit       | 0     |
      | RateLimiting:Register:WindowSeconds     | -1    |

  @unit @REQ-6
  Scenario: Two client addresses have separate limits
    Given the configuration sets RateLimiting:Login:PermitLimit to 2
    And the client 203.0.113.10 has used both login requests
    When the client 203.0.113.11 calls login
    Then the request from 203.0.113.11 is allowed
