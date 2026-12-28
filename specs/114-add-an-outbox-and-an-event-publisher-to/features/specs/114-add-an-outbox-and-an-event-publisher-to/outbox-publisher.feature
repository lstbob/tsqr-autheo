Feature: Autheo publishes integration events through an outbox
  A command writes its integration events to the outbox in its own transaction.
  A background publisher sends the messages to the broker.

  @unit @REQ-1
  Scenario: The broker host is configured
    Given the configuration sets a RabbitMq host
    When autheo builds its services
    Then the RabbitMQ transport is registered
    And the outbox publisher is registered as a hosted service

  @unit @REQ-2
  Scenario Outline: No broker host is configured
    Given the configuration sets the RabbitMq host to "<host>"
    When autheo builds its services
    Then no service of the RabbitMQ package is registered
    And no outbox publisher is registered

    Examples:
      | host |
      |      |
      |      |

  @unit @REQ-3
  Scenario: A command writes its event to the outbox in its own transaction
    Given a command publishes an integration event
    When the command commits
    Then the outbox holds one pending message for the event

  @unit @REQ-4
  Scenario: A rolled back command leaves no outbox message
    Given a command publishes an integration event
    When the command rolls back
    Then the outbox holds no message for the event

  @unit @REQ-5
  Scenario: A due message reaches the broker
    Given the outbox holds a due message
    And the broker is reachable
    When the outbox publisher runs
    Then the broker receives the event under its event name
    And the message is marked as processed

  @unit @REQ-6
  Scenario: One failing message does not stop the next one
    Given the outbox holds two due messages
    And publishing the first message fails
    When the outbox publisher runs
    Then the first message stores the error and one attempt
    And the second message is published and marked as processed

  @unit @REQ-7
  Scenario: Autheo starts and signs users in without a broker
    Given the broker is unreachable
    When autheo starts
    Then a registered user can sign in

  @unit @REQ-8
  Scenario: The publisher start is repeated until the broker is reachable
    Given the broker is unreachable when autheo starts
    When the broker becomes reachable
    Then the outbox publisher starts in the background without a restart of autheo
    And a pending outbox message reaches the broker

  @unit @REQ-9
  Scenario: The fixture loads the migrations after the infra scripts
    Given the integration fixture starts a PostgreSQL container
    When the fixture prepares the database
    Then the infra scripts of autheo are applied first
    And the scripts of the autheo migrations folder are applied after them in file-name order
    And the table OutboxMessages exists

  @unit @REQ-10
  Scenario: The containers use dummy passwords
    Given the integration fixture
    When it creates the PostgreSQL and RabbitMQ containers
    Then each password contains dummy
