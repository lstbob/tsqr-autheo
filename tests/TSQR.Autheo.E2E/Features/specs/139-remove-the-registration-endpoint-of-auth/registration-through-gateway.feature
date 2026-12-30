@e2e
Feature: Registration through the gateway
  The gateway sends the registration to identity. identity publishes UserRegistered,
  and autheo creates the account and sends the link.

  @api @REQ-5
  Scenario: A registration through the gateway sends the registration link
    Given a new user with a unique email
    When I register the new user
    Then the response status is 202
    When I open the password link in the email
    Then the password link is found

  @api @REQ-6
  Scenario: The link of a registration through the gateway sets the first password
    Given a new user with a unique email
    When I register the new user
    Then the response status is 202
    When I sign in as the new user
    Then the response status is 400
    When I open the password link in the email
    And I set the new password "Emailed-Pass-456!" with the link
    Then the response status is 200
    When I sign in as the new user
    Then the response status is 200
