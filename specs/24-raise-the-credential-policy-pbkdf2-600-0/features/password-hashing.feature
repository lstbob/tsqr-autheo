Feature: Password hashing strength
  Autheo stores passwords as PBKDF2-HMAC-SHA256 hashes with 600 000 iterations.
  Older hashes with fewer iterations still work and are upgraded at the next successful login.

  @unit @REQ-1
  Scenario: A new password is hashed with 600 000 iterations
    When autheo hashes a new password
    Then the stored hash records 600000 iterations

  @unit @REQ-2
  Scenario: A password stored with 100 000 iterations still verifies
    Given a stored hash of the password "Legacy-Passw0rd" with 100000 iterations
    When autheo verifies the password "Legacy-Passw0rd" against the stored hash
    Then the verification succeeds
    And autheo reports that the stored hash needs a rehash

  @unit @REQ-3
  Scenario: A successful login upgrades an old hash
    Given a user whose stored hash has fewer than 600000 iterations
    When the user logs in with the correct password
    Then the login succeeds
    And the stored hash of the user records 600000 iterations

  @unit @REQ-3
  Scenario: A successful login keeps a current hash
    Given a user whose stored hash has 600000 iterations
    When the user logs in with the correct password
    Then the login succeeds
    And the stored hash of the user does not change

  @unit @REQ-15
  Scenario: A login for an unknown email runs one verification against the dummy hash
    Given no user has the email "nobody@example.com"
    When someone logs in as "nobody@example.com" with any password
    Then autheo runs exactly one password verification against the dummy hash
    And the login is rejected with "Invalid email or password."

  @unit @REQ-15
  Scenario: A login for an inactive user runs one verification
    Given an inactive user
    When the user logs in with the correct password
    Then autheo runs exactly one password verification
    And the login is rejected with "Invalid email or password."

  @unit @REQ-15
  Scenario: The dummy hash costs the same as a real hash
    When autheo makes its dummy hash
    Then the dummy hash records 600000 iterations
    And no password matches the dummy hash
