Feature: Autheo exports the stored role names for the grant backfill
  Identity needs the pairs (sub, role name) of every user whose role is not Regular.
  The endpoint is internal, guarded by the X-Internal-Api-Key header, and paginated.
  It is outside /api, so the gateway cannot reach it and only unit and integration tests prove it.

  @unit @REQ-1
  Scenario: The listing returns the users whose role is not Regular
    Given users with the roles Admin, Repairman, LocationCoordinator and Regular
    When a caller sends GET /internal/users/roles with the configured internal API key
    Then the answer is 200
    And the page lists the Admin, Repairman and LocationCoordinator users
    And the page does not list the Regular user

  @unit @REQ-2
  Scenario Outline: A call without a valid key is rejected
    Given users with the roles Admin and Repairman
    When a caller sends GET /internal/users/roles <key_state>
    Then the answer is 403
    And the answer contains no sub and no role name

    Examples:
      | key_state                                      |
      | without the X-Internal-Api-Key header          |
      | with a wrong X-Internal-Api-Key header         |
      | with only the gateway service credential       |

  @unit @REQ-3
  Scenario: A service with no configured key rejects every call
    Given no internal API key is configured
    When a caller sends GET /internal/users/roles with an empty X-Internal-Api-Key header
    Then the call is rejected
    And a call with any other key value is rejected

  @unit @REQ-4
  Scenario: Each item has only the sub and the role name
    Given an Admin user with the email "root@example.org" and the name "Root Admin"
    When a caller sends GET /internal/users/roles with the configured internal API key
    Then each item has exactly the properties "sub" and "role"
    And the answer does not contain "root@example.org"
    And the answer does not contain "Root Admin"

  @unit @REQ-5
  Scenario: The pages cover all users without overlap
    Given 5 users whose role is not Regular
    When a caller reads the list with pageSize 2 from page 1 until a page is empty
    Then the pages together contain each of the 5 users exactly once
    And the order of the items is the order of the sub
    And the total count is the same on every page
    And a page after the last page has no items

  @unit @REQ-6
  Scenario Outline: An invalid page request is refused
    When a caller sends GET /internal/users/roles with page <page> and pageSize <pageSize> and the configured internal API key
    Then the answer is 400

    Examples:
      | page | pageSize |
      | 0    | 10       |
      | -1   | 10       |
      | 1    | 0        |
      | 1    | 501      |

  @unit @REQ-7
  Scenario: The route is internal
    When the routes of the autheo service are read
    Then GET /internal/users/roles is routed to the role listing
    And no route under /api lists user roles
