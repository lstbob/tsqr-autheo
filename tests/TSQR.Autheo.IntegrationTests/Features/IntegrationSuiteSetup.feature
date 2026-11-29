Feature: Autheo integration test suite setup
  The suite runs the autheo WebApi against a real PostgreSQL 16 database.

  @unit @REQ-1
  Scenario: The Integration filter selects every integration test
    Given the project TSQR.Autheo.IntegrationTests is in the solution
    When the filter FullyQualifiedName~Integration selects tests
    Then every integration test is selected
    And the unit filter FullyQualifiedName!~Integration selects none of them

  @api @REQ-2
  Scenario: The WebApi runs in memory against a PostgreSQL container
    Given a PostgreSQL 16 container from Testcontainers is running
    When the suite sends a request to the in-memory autheo WebApi
    Then the WebApi answers from the database in the container

  @api @REQ-3
  Scenario: The init scripts are applied in file-name order
    Given the autheo init scripts are in tsqr-deploy/infra
    When the suite starts
    Then the scripts run in file-name order
    And the tables Users, RefreshTokens and PasswordResetTokens exist

  @api @REQ-4
  Scenario: The init scripts are safe to run twice
    Given the autheo init scripts ran once
    When the suite applies the scripts a second time
    Then no script reports an error

  @unit @REQ-14
  Scenario: Missing init scripts stop the suite with a clear message
    Given the init script directory does not exist
    When the suite looks for the autheo init scripts
    Then the suite fails with a message that names the missing directory
