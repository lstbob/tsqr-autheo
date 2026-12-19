Feature: Community claim from the local membership projection
  autheo takes the community_id claim from its own projection of community
  membership, which the Communities events keep current. It does not call
  the tool library on login or refresh.

  Background:
    Given autheo runs without any tool library setting
    And a registered user "neighbour@townssquare.local"

  @unit @REQ-1 @REQ-2 @REQ-4
  Scenario: A member who joined a community signs in while the tool library is stopped
    Given the tool library is stopped
    And Communities reported that the user joined community 7
    When the user signs in
    Then the access token has the community_id 7

  @unit @REQ-1 @REQ-2
  Scenario: A member refreshes the session while the tool library is stopped
    Given the tool library is stopped
    And Communities reported that the user joined community 7
    And the user is signed in
    When the user refreshes the session
    Then the new access token has the community_id 7

  @unit @REQ-5
  Scenario: A member who left a community loses the claim on the next token
    Given Communities reported that the user joined community 7
    And the user is signed in
    And Communities reported that the user left community 7
    When the user refreshes the session
    Then the new access token has no community_id

  @unit @REQ-6 @REQ-4
  Scenario: The same join event delivered twice is applied once
    Given Communities reported that the user joined community 7 with event "e-1"
    When the event "e-1" is delivered again
    Then the user has exactly one membership in community 7
    And the event "e-1" is recorded as processed once

  @unit @REQ-6 @REQ-5
  Scenario: A redelivered leave event does not undo a later re-join
    Given Communities reported that the user left community 7 with event "e-2"
    And Communities later reported that the user joined community 7 again
    When the event "e-2" is delivered again
    And the user signs in
    Then the access token has the community_id 7

  @unit @REQ-7
  Scenario: A user with no membership gets no community claim
    Given Communities never reported a membership for the user
    When the user signs in
    Then the access token has no community_id

  @unit @REQ-8
  Scenario: An older join that arrives after a newer leave is ignored
    Given Communities reported that the user left community 7 at 10:00
    When a join of the user to community 7 that occurred at 09:00 arrives
    And the user signs in
    Then the access token has no community_id

  @unit @REQ-9
  Scenario: The most recently joined active community is used
    Given Communities reported that the user joined community 3 at 09:00
    And Communities reported that the user joined community 5 at 10:00
    When the user signs in
    Then the access token has the community_id 5

  @unit @REQ-10
  Scenario: A membership event without a community is skipped
    Given a join event for the user without a community id
    When autheo handles the event
    Then the event is recorded as processed
    And the user has no membership

  @unit @REQ-3
  Scenario: autheo has no tool library client or setting
    When autheo starts with its default configuration
    Then autheo has no HTTP client for the tool library
    And the configuration has no ToolLibrary section

  @unit @REQ-11
  Scenario: The membership init script is additive and can run twice
    Given an autheo database with the existing init scripts applied
    When the community membership init script runs twice
    Then the community membership and processed event tables exist
    And no error is reported

  @unit @REQ-12
  Scenario: The backfill imports tool library members and can run again
    Given the tool library links the user to a member of community 4
    And Communities reported that another user left community 4
    When the backfill runs twice
    Then the user has an active membership in community 4
    And the other user's membership in community 4 stays left
