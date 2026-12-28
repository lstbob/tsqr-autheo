Feature: Update the email and the name from identity events
  Identity owns the email and the name of a user (ADR 0002). Autheo keeps a
  copy and applies only newer versions, so a late event never brings back an
  old value. These events arrive over the broker, not over HTTP, so the
  scenarios are proved by unit tests and broker integration tests.

  Background:
    Given a confirmed user "ada@example.org" named "Ada Lovelace" with email version 1 and name version 1
    And the user has the password "dummy-Passw0rd"

  @unit @REQ-1
  Scenario: A newer email version replaces the email
    When identity reports the new email " Ada.L@Example.org " with email version 2 for the user
    Then the stored email of the user is "ada.l@example.org"
    And the stored email version of the user is 2

  @unit @REQ-2
  Scenario: A late email event does not bring back an old email
    Given identity reported the new email "ada.new@example.org" with email version 3 for the user
    When identity reports the new email "ada.old@example.org" with email version 2 for the user
    Then the stored email of the user is "ada.new@example.org"
    And the stored email version of the user is 3
    And no "UserEmailChangeRejected" event is written to the outbox

  @unit @REQ-2
  Scenario: A repeated email version changes nothing
    When identity reports the new email "other@example.org" with email version 1 for the user
    Then the stored email of the user is "ada@example.org"
    And the stored email version of the user is 1

  @unit @REQ-3 @REQ-4
  Scenario: Only the new email signs in after the change
    When identity reports the new email "ada.l@example.org" with email version 2 for the user
    Then a sign-in with "ada.l@example.org" and "dummy-Passw0rd" succeeds
    And a sign-in with "ada@example.org" and "dummy-Passw0rd" is refused

  @unit @REQ-5 @REQ-6 @REQ-14
  Scenario: An email that another user has is rejected
    Given another confirmed user has the email "grace@example.org"
    When identity reports the new email "grace@example.org" with email version 2 for the user
    Then the stored email of the user is "ada@example.org"
    And the stored email version of the user is 1
    And the outbox holds one "UserEmailChangeRejected" event for the user with the rejected email "grace@example.org" and email version 2

  @unit @REQ-7
  Scenario: The email of an expired, unconfirmed registration is free
    Given an unconfirmed registration for "grace@example.org" expired yesterday
    When identity reports the new email "grace@example.org" with email version 2 for the user
    Then the stored email of the user is "grace@example.org"
    And the expired registration no longer exists
    And no "UserEmailChangeRejected" event is written to the outbox

  @unit @REQ-8
  Scenario: A newer name version replaces the name
    When identity reports the name "  Augusta Ada King  " with name version 2 for the user
    Then the stored full name of the user is "Augusta Ada King"
    And the stored name version of the user is 2

  @unit @REQ-9
  Scenario: A late name event does not bring back an old name
    Given identity reported the name "Augusta Ada King" with name version 3 for the user
    When identity reports the name "Ada Byron" with name version 2 for the user
    Then the stored full name of the user is "Augusta Ada King"

  @unit @REQ-10
  Scenario: The next token carries the new name
    Given the user holds a refresh token
    When identity reports the name "Augusta Ada King" with name version 2 for the user
    And the user refreshes the token
    Then the name claim of the new access token is "Augusta Ada King"

  @unit @REQ-11
  Scenario Outline: An event that cannot apply changes nothing
    When identity reports <event> for <subject>
    Then no user changes
    And a warning with the event id is logged

    Examples:
      | event                                            | subject         |
      | the new email "x@example.org" with version 2     | an unknown user |
      | the new email "x@example.org" with version 2     | an empty user id|
      | the new email "not-an-email" with version 2      | the user        |
      | the name "   " with version 2                    | the user        |

  @unit @REQ-12
  Scenario: The change, the inbox row and the outbox row commit together
    Given another confirmed user has the email "grace@example.org"
    When identity reports the new email "grace@example.org" with email version 2 for the user
    Then the handler does not commit on its own
    And the inbox row and the "UserEmailChangeRejected" outbox row are committed in the same transaction

  @unit @REQ-13
  Scenario: Logs show the user id only
    Given another confirmed user has the email "grace@example.org"
    When identity reports the new email "grace@example.org" with email version 2 for the user
    And identity reports the name "   " with name version 2 for the user
    Then the logs name the user id
    And the logs contain neither "grace@example.org" nor "ada@example.org" nor "Ada Lovelace"
