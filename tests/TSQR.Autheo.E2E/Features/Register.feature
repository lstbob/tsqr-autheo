@e2e
Feature: Registration
  A new person creates a user account. The link in the email sets the first password.

  @api @REQ-9
  Scenario: A new user registers
    Given a new user with a unique email
    When I register the new user
    Then the response status is 200
    When I sign in as the new user
    Then the response status is 400
    When I open the password link in the email
    And I set the new password "Emailed-Pass-456!" with the link
    Then the response status is 200
    When I sign in as the new user
    Then the response status is 200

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
  Scenario: A known email gets the same answer and an email
    Given a new user with a unique email
    And the new user is registered
    When I register the new user
    Then the response status is 200
    And the user gets the email "You already have a TownsSquare account"
