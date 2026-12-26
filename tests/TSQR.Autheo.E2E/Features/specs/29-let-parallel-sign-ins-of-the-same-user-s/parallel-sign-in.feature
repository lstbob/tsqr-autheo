@e2e
Feature: Parallel sign-in of the same user
  A user who signs in from several tabs or devices at the same time gets tokens on every request.

  @api @REQ-1
  Scenario: Four parallel sign-ins of the admin all succeed
    When I sign in as the admin four times at the same time
    Then every response status is 200
