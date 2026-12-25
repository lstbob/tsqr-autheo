Feature: Parallel sign-in of the same user
  A user who signs in from several tabs or devices at the same time gets tokens on every request.

  @unit @REQ-2
  Scenario: A successful sign-in stores only the sign-in time and ignores the row version
    Given a registered user whose Users row has been changed by another request after it was read
    When the user signs in with the correct password
    Then the sign-in succeeds
    And the sign-in time of the user is stored
    And no row version check was used for the write

  @unit @REQ-3
  Scenario: A successful sign-in keeps a change that another request made to the user
    Given a registered user whose full name is changed by another request while the user signs in
    When the user signs in with the correct password
    Then the sign-in succeeds
    And the stored full name is the one set by the other request

  @unit @REQ-4
  Scenario: A password rehash does not overwrite a newer password
    Given a registered user whose stored hash needs a rehash
    And the password of the user is changed by another request before the rehash is stored
    When the user signs in with the old correct password
    Then the sign-in succeeds
    And the stored password hash is the one set by the other request

  @unit @REQ-5
  Scenario: A password change based on a stale row version is refused
    Given two requests have read the same Users row of a user
    When the first request changes the password and the second request changes the password
    Then the second request is refused with a conflict on "Users"
    And the stored password hash is the one set by the first request

  @unit @REQ-6
  Scenario: Failed sign-ins still lock the account
    Given a registered user
    When the user signs in with a wrong password as many times as the lockout allows
    Then the next sign-in is refused with "Too many failed sign-in attempts. Try again later."
