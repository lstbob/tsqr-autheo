Feature: Autheo has no registration endpoint
  identity takes the registration and publishes UserRegistered. autheo keeps the
  account creation from the event, the link, the password step and the reset.

  @unit @REQ-1
  Scenario: The registration endpoint does not exist
    Given the autheo service is running
    When a client sends POST /api/auth/register to the autheo service
    Then the answer is 404
    And the authentication controller has no action routed to POST register

  @unit @REQ-2
  Scenario: A UserRegistered event creates the account and sends the link
    Given no account has the email "ada@example.org"
    When the autheo service handles a new UserRegistered event for "ada@example.org"
    Then an unconfirmed Regular account with that email exists
    And exactly one registration link is sent to "ada@example.org"

  @unit @REQ-3
  Scenario: The registration link sets the first password
    Given an account created from a UserRegistered event
    When the user sets a password with the registration link
    Then the account is confirmed
    And the user can sign in with that email and password

  @unit @REQ-4
  Scenario: A forgot-password request for an unconfirmed account sends a registration link
    Given an unconfirmed account whose registration has not expired
    When the user requests a password reset
    Then a registration link is sent to the email of the account

  @unit @REQ-7
  Scenario: Only the login and forgot-password policies exist
    When the autheo service builds its rate-limit policies
    Then the policies are "auth-login" and "auth-forgot-password"
    And the rate-limit options have no Register limit
