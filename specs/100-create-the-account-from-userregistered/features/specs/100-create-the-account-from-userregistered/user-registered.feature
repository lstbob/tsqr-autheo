Feature: Create the account from UserRegistered
  Identity owns the registration (ADR 0002, stage 2). When a user registers in
  identity, identity publishes UserRegistered over the broker. Autheo creates
  an account without a usable password and sends the link to set the password.
  The 24 hours of the unconfirmed account start at the OccurredOn time of the
  event, because identity deletes its unconfirmed user 24 hours after the
  registration. These events arrive over the broker, not over HTTP, so the
  scenarios are proved by unit tests and broker integration tests. Logs show
  the UserId only.

  Background:
    Given the current time is "2026-12-29T12:00:00Z"

  @unit @REQ-1
  Scenario: A new registration creates an unconfirmed account without a usable password
    When identity reports the registration of user "u1" with email "  Ada@Example.org " and name "  Ada Lovelace  ", occurred one hour ago
    Then an unconfirmed Regular account with the id of "u1", the email "ada@example.org" and the name "Ada Lovelace" exists
    And a sign-in with "ada@example.org" and "dummy-Passw0rd" is refused

  @unit @REQ-2
  Scenario: The link expires 24 hours after the registration in identity
    When identity reports the registration of user "u1" with email "ada@example.org" and name "Ada Lovelace", occurred 2 hours ago
    Then one registration link is sent to "ada@example.org"
    And the link expires at "2026-12-30T10:00:00Z"

  @unit @REQ-2
  Scenario: A late delivery does not extend the link
    When identity reports the registration of user "u1" with email "ada@example.org" and name "Ada Lovelace", occurred 23 hours and 59 minutes ago
    Then one registration link is sent to "ada@example.org"
    And the link expires at "2026-12-29T12:01:00Z"

  @unit @REQ-2
  Scenario: An event with a time in the future does not give a longer link
    When identity reports the registration of user "u1" with email "ada@example.org" and name "Ada Lovelace", occurred 10 minutes from now
    Then the link expires at "2026-12-30T12:00:00Z"

  @unit @REQ-3
  Scenario: An event older than 24 hours creates nothing
    When identity reports the registration of user "u1" with email "ada@example.org" and name "Ada Lovelace", occurred 25 hours ago
    Then no account exists for "u1"
    And no registration link is sent
    And the log lines contain the id of "u1" and no email address and no name

  @unit @REQ-3
  Scenario: An event of exactly 24 hours is already stale
    When identity reports the registration of user "u1" with email "ada@example.org" and name "Ada Lovelace", occurred 24 hours ago
    Then no account exists for "u1"
    And no registration link is sent

  @unit @REQ-4
  Scenario: A confirmed account that has the email blocks the event
    Given a confirmed user "other" has the email "ada@example.org"
    When identity reports the registration of user "u1" with email "ada@example.org" and name "Ada Lovelace", occurred one hour ago
    Then no account exists for "u1"
    And the account "other" is unchanged
    And no registration link is sent
    And the log lines contain the id of "u1" and no email address and no name

  @unit @REQ-4
  Scenario: An unexpired, unconfirmed registration that has the email blocks the event
    Given an unconfirmed registration "other" for "ada@example.org" was created 2 hours ago
    When identity reports the registration of user "u1" with email "ada@example.org" and name "Ada Lovelace", occurred one hour ago
    Then no account exists for "u1"
    And no registration link is sent

  @unit @REQ-10
  Scenario: The email of an expired, unconfirmed registration is free
    Given an unconfirmed registration "old" for "ada@example.org" was created 25 hours ago
    When identity reports the registration of user "u1" with email "ada@example.org" and name "Ada Lovelace", occurred one hour ago
    Then the registration "old" no longer exists
    And an unconfirmed Regular account with the id of "u1" and the email "ada@example.org" exists
    And one registration link is sent to "ada@example.org"

  @unit @REQ-5
  Scenario: A repeated event creates no second account
    Given identity reported the registration of user "u1" with email "ada@example.org" and name "Ada Lovelace", occurred one hour ago
    When identity reports the registration of user "u1" with email "ada@example.org" and name "Ada Lovelace", occurred one hour ago
    Then exactly one account exists for "u1"
    And exactly one registration link is open for "u1"

  @unit @REQ-5
  Scenario: A repeated delivery of the same event id changes nothing
    Given the broker delivered an event with the registration of user "u1" with email "ada@example.org"
    When the broker delivers the same event id again
    Then exactly one account exists for "u1"
    And exactly one registration link was sent

  @unit @REQ-6
  Scenario: A failed send fails the delivery
    Given the email sender fails
    When identity reports the registration of user "u1" with email "ada@example.org" and name "Ada Lovelace", occurred one hour ago
    Then the handler fails so that the broker delivers the event again

  @unit @REQ-6 @REQ-7
  Scenario: A failed send leaves no account, no link and no inbox row, and the next delivery works
    Given the email sender fails
    When the broker delivers an event with the registration of user "u1" with email "ada@example.org"
    Then the database holds no account for "u1", no password link and no inbox row for the event
    When the email sender works again
    And the broker delivers the same event id again
    Then an unconfirmed Regular account with the id of "u1" exists
    And one registration link was sent to "ada@example.org"
    And the database holds the inbox row of the event

  @unit @REQ-7
  Scenario: The account, the link and the inbox row are committed together
    When the broker delivers an event with the registration of user "u1" with email "ada@example.org"
    Then the account of "u1", one open password link and the inbox row of the event exist after one commit

  @unit @REQ-8 @REQ-9
  Scenario: Logs and events hold no personal data, no password and no token
    Given the email sender fails
    When identity reports the registration of user "u1" with email "ada@example.org" and name "Ada Lovelace", occurred one hour ago
    Then the log lines contain no email address, no name, no link token and no value that contains "dummy"
    And the outbox holds no event

  @unit @REQ-11
  Scenario Outline: An event that cannot make an account is skipped without an error
    When identity reports the registration of user "<user>" with email "<email>" and name "<name>", occurred one hour ago
    Then no account exists for "<user>"
    And no registration link is sent
    And the handler completes without an error

    Examples:
      | user  | email           | name         |
      | empty | ada@example.org | Ada Lovelace |
      | u1    | not-an-email    | Ada Lovelace |
      | u1    | ada@example.org | (blank)      |

  @unit @REQ-12
  Scenario: The consumer has a handler for UserRegistered only with a broker host
    When the service starts with "RabbitMq:Host" set
    Then the integration event consumer has one handler for "UserRegistered"
    When the service starts without "RabbitMq:Host"
    Then no integration event handler is registered

  @unit @REQ-13
  Scenario: The HTTP registration still creates an account and sends the link
    When a visitor registers with the email "ada@example.org" and the name "Ada Lovelace" over the HTTP endpoint
    Then an unconfirmed Regular account with the email "ada@example.org" exists
    And the link expires 24 hours after the creation of the account

  @unit @REQ-14
  Scenario: The link of the event sets the first password
    Given identity reported the registration of user "u1" with email "ada@example.org" and name "Ada Lovelace", occurred one hour ago
    When the user sets the password "dummy-Passw0rd1!" with the link
    Then the account of "u1" is confirmed
    And a sign-in with "ada@example.org" and "dummy-Passw0rd1!" succeeds
