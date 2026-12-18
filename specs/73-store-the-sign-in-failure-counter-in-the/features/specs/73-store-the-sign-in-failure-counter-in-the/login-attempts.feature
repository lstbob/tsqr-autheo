Feature: Sign-in failure counter in the autheo database
  The sign-in failure counter is stored in the login_attempts table, so the
  account lockout survives a restart and holds across autheo instances.

  @unit @REQ-3
  Scenario: Two trackers that share one database admit exactly five of 200 parallel attempts
    Given two login attempt trackers that share one database
    When 200 attempts for one email arrive in parallel, split over both trackers
    Then exactly 5 attempts are admitted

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
