Feature: Cancel open password links when the email changes
  A password link belongs to the user and not to the email address. When the
  email changes, a link that went to the old address must stop working. The
  change-email command is internal (identity service credential only) and
  UserEmailChanged arrives over the broker, so the scenarios are proved by
  unit tests and integration tests, not by the e2e suite.

  Background:
    Given a confirmed user "ada@example.org" with email version 1
    And the user has the password "dummy-Passw0rd"
    And the user has an open password link

  @unit @REQ-1 @REQ-12
  Scenario: A change-email command cancels the open link
    When the email of the user is changed to "ada.new@example.org" with the change-email command
    Then the open password link of the user is cancelled
    And setting a password with the old link is refused

  @unit @REQ-1
  Scenario: A change-email command cancels the links of that user only
    Given another user has an open password link
    When the email of the user is changed to "ada.new@example.org" with the change-email command
    Then the open password link of the other user is still valid

  @unit @REQ-2 @REQ-12
  Scenario: A newer UserEmailChanged event cancels the open link
    When identity reports the new email "ada.new@example.org" with email version 2 for the user
    Then the open password link of the user is cancelled
    And setting a password with the old link is refused

  @unit @REQ-3
  Scenario Outline: A change-email command with the same address cancels no link
    When the email of the user is changed to "<email>" with the change-email command
    Then the open password link of the user is still valid

    Examples:
      | email             |
      | ada@example.org   |
      |  ADA@Example.org  |

  @unit @REQ-4
  Scenario: A change-email command with an invalid email cancels no link
    When the email of the user is changed to "not-an-email" with the change-email command
    Then the command fails with a validation error
    And the open password link of the user is still valid

  @unit @REQ-4
  Scenario: A change-email command for an unknown user cancels no link
    When the email of an unknown user is changed to "ada.new@example.org" with the change-email command
    Then the command fails with a not found error
    And the open password link of the user is still valid

  @unit @REQ-4
  Scenario: A change-email command to an address of another user cancels no link
    Given a confirmed user "grace@example.org"
    When the email of the user is changed to "grace@example.org" with the change-email command
    Then the command fails with a validation error
    And the open password link of the user is still valid

  @unit @REQ-5
  Scenario: A late UserEmailChanged event cancels no link
    Given identity reported the new email "ada.new@example.org" with email version 3 for the user
    And the user requested a new password link
    When identity reports the new email "ada.old@example.org" with email version 2 for the user
    Then the open password link of the user is still valid

  @unit @REQ-5
  Scenario: A repeated UserEmailChanged event cancels no link
    When identity reports the new email "other@example.org" with email version 1 for the user
    Then the open password link of the user is still valid

  @unit @REQ-6
  Scenario: A newer version with the same email cancels no link
    When identity reports the new email " Ada@Example.org " with email version 2 for the user
    Then the stored email version of the user is 2
    And the open password link of the user is still valid

  @unit @REQ-7
  Scenario Outline: An invalid UserEmailChanged event cancels no link
    When identity reports the new email "<email>" with email version 2 for the user
    Then the open password link of the user is still valid

    Examples:
      | email         |
      | not-an-email  |
      |               |

  @unit @REQ-7
  Scenario: A UserEmailChanged event for an unknown user cancels no link
    When identity reports the new email "ada.new@example.org" with email version 2 for an unknown user
    Then the open password link of the user is still valid

  @unit @REQ-8
  Scenario: A rejected UserEmailChanged event keeps the open link valid
    Given a confirmed user "grace@example.org"
    When identity reports the new email "grace@example.org" with email version 2 for the user
    Then a "UserEmailChangeRejected" event is written to the outbox
    And the open password link of the user is still valid

  @unit @REQ-9 @REQ-12
  Scenario: A link that the user requests after the change works
    Given identity reported the new email "ada.new@example.org" with email version 2 for the user
    When the user requests a password link
    Then the new link sets the password of the user
    And setting a password with the link from before the change is refused

  @unit @REQ-10
  Scenario: An unconfirmed user gets a new link after the email changed
    Given an unconfirmed user "new.member@example.org" with an open registration link
    And identity reported the new email "member@example.org" with email version 1 for the user
    When the user requests a password link
    Then the new link sets the password of the user
    And setting a password with the link from before the change is refused

  @unit @REQ-11
  Scenario: The log of an applied email change shows the UserId only
    When identity reports the new email "ada.new@example.org" with email version 2 for the user
    Then the log lines of the handler contain the UserId
    And the log lines of the handler contain no email address and no token
