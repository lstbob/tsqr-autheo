@e2e
Feature: Registration
  A new person creates a user account. The account always has the role Regular.

  @api @REQ-9
  Scenario: A new user registers
    Given a new user with a unique email
    When I register the new user
    Then the response status is 200
    And the response JSON has "id"
    And the response JSON "role" is "Regular"

  @api @REQ-10
  Scenario: A registered user signs in
    Given a new user with a unique email
    And the new user is registered
    When I sign in as the new user
    Then the response status is 200
    And the response JSON "user.role" is "Regular"
    And the access token claim "role" is "Regular"
    And the access token subject is the user in the response

  @api @REQ-11
  Scenario: A duplicate email is rejected
    Given a new user with a unique email
    And the new user is registered
    When I register the new user
    Then the response status is 400
    And the response JSON has "message"
