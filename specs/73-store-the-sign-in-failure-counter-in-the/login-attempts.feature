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

  @unit @REQ-3
  Scenario: Two trackers that share one database admit exactly five of 200 parallel attempts
    Given two login attempt trackers that share one database
    When 200 attempts for one email arrive in parallel, split over both trackers
    Then exactly 5 attempts are admitted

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

  @unit @REQ-6
  Scenario: The email key is normalised
    Given a login attempt tracker on the database
    When attempts arrive for " A@Example.com " and for "a@example.com"
    Then both attempts are counted in the one row with the key "a@example.com"

  @unit @REQ-7
  Scenario: Failures outside the window start a new count
    Given an email with 4 counted failures
    And the failure window of 15 minutes has passed
    When another attempt arrives for the email
    Then the email is not locked
    And the email has 1 counted failure

  @unit @REQ-2
  Scenario: The lock holds before the lockout duration ends
    Given an email that was locked 14 minutes ago
    When another attempt arrives for the email
    Then the attempt is refused

  @unit @REQ-8
  Scenario: The lock ends after the lockout duration
    Given an email that was locked 15 minutes ago
    When another attempt arrives for the email
    Then the attempt is admitted

  @unit @REQ-9
  Scenario: Expired rows are removed
    Given an email whose lock and failure window have passed
    When the clean-up runs during an attempt for another email
    Then the login_attempts table holds no row for the first email

  @unit @REQ-10
  Scenario: The WebApi uses the database tracker
    Given the autheo WebApi is configured with a connection string
    When the WebApi resolves the login attempt tracker
    Then the tracker is the database-backed tracker
    And no database connection is opened
