Feature: Publish AccountConfirmed, also for the existing users
  Autheo tells identity about every confirmed user, so that both services
  hold the same email for that user.

  @unit @REQ-1 @REQ-4
  Scenario: Setting the first password publishes AccountConfirmed
    Given a registered user who has not confirmed the email address
    When the user sets the first password with the registration link
    Then one AccountConfirmed event with the user id and the email of the user is in the outbox
    And the event is named AccountConfirmed

  @unit @REQ-2
  Scenario: A rolled-back first password leaves no event
    Given a registered user who has not confirmed the email address
    And another change to the same user is committed first
    When the user sets the first password with the registration link
    Then the password is not stored
    And no AccountConfirmed event for that user is in the outbox

  @unit @REQ-3
  Scenario: A password reset by a confirmed user publishes nothing
    Given a user who has confirmed the email address
    When the user sets a new password with a password reset link
    Then no AccountConfirmed event is written

  @unit @REQ-5 @REQ-7
  Scenario: The backfill publishes AccountConfirmed for each confirmed user
    Given two users who have confirmed the email address
    And one user who has not confirmed the email address
    When the AccountConfirmed backfill job runs
    Then one AccountConfirmed event with the current email is in the outbox for each confirmed user
    And no AccountConfirmed event is in the outbox for the unconfirmed user

  @unit @REQ-6
  Scenario: Running the backfill again adds nothing
    Given a user who has confirmed the email address
    And the AccountConfirmed backfill job has run once
    When the AccountConfirmed backfill job runs again
    Then the outbox still holds one AccountConfirmed event for that user

  @unit @REQ-6
  Scenario: The backfill adds nothing after the first password event
    Given a user who set the first password with the registration link
    When the AccountConfirmed backfill job runs
    Then the outbox still holds one AccountConfirmed event for that user

  @unit @REQ-8
  Scenario: The backfill runs when it is enabled
    Given the configuration sets AccountConfirmedBackfill:Enabled to true
    When the autheo service starts
    Then the AccountConfirmed backfill job is registered to run in the background

  @unit @REQ-9
  Scenario: The backfill does not run by default
    Given the configuration does not set AccountConfirmedBackfill:Enabled
    When the autheo service starts
    Then no AccountConfirmed backfill job is registered

  @unit @REQ-10
  Scenario: The comparison passes when the emails match
    Given every confirmed autheo user has a profile with the same email in identity, apart from case and spaces
    When the operator runs the email comparison script
    Then the script exits with status 0

  @unit @REQ-11
  Scenario Outline: The comparison fails when an email does not match
    Given a confirmed autheo user whose identity profile email is <state>
    When the operator runs the email comparison script
    Then the script prints the user id of that user
    And the script does not print the email
    And the script exits with a non-zero status

    Examples:
      | state     |
      | missing   |
      | different |
