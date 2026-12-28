Feature: autheo consumes community membership events from RabbitMQ
  autheo keeps its community membership projection current from the events
  MemberJoinedCommunity and MemberLeftCommunity that the broker delivers.

  @unit @REQ-1
  Scenario: The broker host is configured
    Given the configuration sets a RabbitMq host and the consumer service name "tsqr-autheo"
    When the autheo service builds its services
    Then the integration event consumer is registered for "tsqr-autheo"
    And exactly one handler is mapped to "MemberJoinedCommunity"
    And exactly one handler is mapped to "MemberLeftCommunity"

  @unit @REQ-2
  Scenario: No broker host is configured
    Given the configuration sets no RabbitMq host
    When the autheo service builds its services
    Then no broker service is registered
    And no integration event handler is registered

  @unit @REQ-3
  Scenario: A delivered MemberJoinedCommunity is recorded with its inbox row
    Given the broker delivers a MemberJoinedCommunity for a user and community 7
    When the autheo service handles the delivery
    Then the user is an active member of community 7 in the projection
    And the inbox holds the event id for the consumer "tsqr-autheo"
    And both changes are committed in one transaction

  @unit @REQ-4
  Scenario: A delivered MemberLeftCommunity is recorded with its inbox row
    Given the user is an active member of community 7 in the projection
    And the broker delivers a MemberLeftCommunity for the user and community 7
    When the autheo service handles the delivery
    Then the membership of the user in community 7 is marked as left
    And the inbox holds the event id for the consumer "tsqr-autheo"
    And both changes are committed in one transaction

  @unit @REQ-5
  Scenario: A second delivery of the same event changes nothing
    Given the broker delivered a MemberJoinedCommunity and the autheo service handled it
    When the broker delivers the same event id again
    Then no handler runs for the second delivery
    And the projection is unchanged
    And the inbox holds one row for the event id

  @unit @REQ-6
  Scenario: One delivery has one inbox check
    Given the broker delivers a MemberJoinedCommunity
    When the autheo service handles the delivery
    Then the inbox is checked exactly once
    And the check uses the consumer name "tsqr-autheo"

  @unit @REQ-7
  Scenario: A failure rolls back the inbox row and the projection change
    Given the projection write fails for a delivered MemberJoinedCommunity
    When the autheo service handles the delivery
    Then the inbox holds no row for the event id
    And the projection has no membership for the user

  @unit @REQ-8
  Scenario: autheo starts and signs users in without a broker
    Given the configured broker host is unreachable
    When the autheo service starts
    Then the autheo service is running
    And a registered user can sign in with the correct password

  @unit @REQ-9
  Scenario: The consumer start is repeated until the broker is reachable
    Given the configured broker host is unreachable
    And the autheo service is running
    When the broker becomes reachable
    Then the consumer starts in the background without a restart of the autheo service
    And a published MemberJoinedCommunity is recorded in the projection
