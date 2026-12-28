Feature: Autheo reports a failed commit to the caller
  A failed commit must reach the caller. Autheo must not commit an empty
  transaction in its place, because then the data is lost without an error.

  @unit @REQ-1
  Scenario: A temporary error during the commit reaches the caller
    Given a unit of work holds a transaction with one inserted user
    And the database session of the unit of work ends
    When the unit of work saves its changes
    Then the save throws the database error

  @unit @REQ-2
  Scenario: A failed commit stores no row
    Given a unit of work holds a transaction with one inserted user
    And the database session of the unit of work ends
    When the unit of work saves its changes and the commit fails
    Then the database holds no row for that user

  @unit @REQ-3
  Scenario: The unit of work does not retry the commit
    Given a unit of work holds a transaction with one inserted user
    And the database session of the unit of work ends
    When the unit of work saves its changes and the commit fails
    Then the unit of work has made one commit attempt
    And the save did not return as if it succeeded

  @unit @REQ-4
  Scenario: The inbox commit also throws so that the broker sends the event again
    Given an inbox unit of work over a unit of work with one inserted user
    And the database session of the unit of work ends
    When the inbox unit of work commits
    Then the commit throws the database error
    And the database holds no row for that user

  @unit @REQ-5
  Scenario Outline: The transaction is released after a commit
    Given a unit of work holds a transaction with one inserted user
    And the commit <outcome>
    When the unit of work saves its changes
    Then the unit of work holds no open transaction

    Examples:
      | outcome   |
      | succeeds  |
      | fails     |
