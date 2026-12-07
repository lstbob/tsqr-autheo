Feature: Account lockout after failed logins
  Autheo counts failed logins for each email in a 15-minute window.
  Five failures lock logins for that email for 15 minutes.

  @unit @REQ-7
  Scenario: Five failed logins lock the email
    Given a registered user
    And the user failed to log in 4 times in the last 15 minutes
    When the user fails to log in one more time
    Then logins for the email of the user are locked

  @unit @REQ-8
  Scenario: A locked email rejects the correct password
    Given a registered user whose email is locked
    When the user logs in with the correct password
    Then the login is rejected with the error code "AccountLocked"
    And autheo does not verify the password
    And no refresh token is stored

  @unit @REQ-8
  Scenario: The lock ends after 15 minutes
    Given a registered user whose email was locked 15 minutes ago
    When the user logs in with the correct password
    Then the login succeeds

  @unit @REQ-9
  Scenario: A successful login clears the count
    Given a registered user who failed to log in 4 times
    And the user then logged in with the correct password
    When the user fails to log in 4 more times
    Then logins for the email of the user are not locked

  @unit @REQ-10
  Scenario: Failures outside the window start a new count
    Given a registered user who failed to log in 4 times
    And 15 minutes passed
    When the user fails to log in one more time
    Then logins for the email of the user are not locked

  @unit @REQ-11
  Scenario: An unknown email is locked in the same way
    Given no user has the email "nobody@example.com"
    When someone fails to log in as "nobody@example.com" 5 times
    Then logins for "nobody@example.com" are locked
