@e2e
Feature: Sign-in failure counter in the autheo database
  The sign-in failure counter is stored in the login_attempts table, so the
  account lockout survives a restart and holds across autheo instances.

  @api @REQ-1
  Scenario: A failed sign-in is stored in the database
    Given a registered user
    When someone signs in as the user with a wrong password
    Then the login_attempts table holds 1 failure for the user's email

  @api @REQ-2
  Scenario: The lockout survives an autheo restart
    Given a registered user whose email is locked after 5 failed sign-ins
    When the user signs in with the correct password on a newly started autheo instance
    Then the response status is 400
    And the error message is "Too many failed sign-in attempts. Try again later."

  @api @REQ-3
  Scenario: Parallel sign-ins on two instances admit exactly five attempts
    Given two autheo instances that share one database
    And a registered user
    When 200 sign-ins with a wrong password for the user arrive in parallel, split over both instances
    Then exactly 5 answers say "Invalid email or password."
    And 195 answers say "Too many failed sign-in attempts. Try again later."

  @api @REQ-4
  Scenario: Unknown and known emails lock the same way
    Given a registered user with 5 failed sign-ins
    And an email without an account with 5 failed sign-ins
    When a sixth sign-in is sent for each email
    Then both sixth answers have status 400
    And both error messages are "Too many failed sign-in attempts. Try again later."

  @api @REQ-5
  Scenario: A successful sign-in clears the counter
    Given a registered user with 2 failed sign-ins
    When the user signs in with the correct password
    Then the login_attempts table holds no row for the user's email
