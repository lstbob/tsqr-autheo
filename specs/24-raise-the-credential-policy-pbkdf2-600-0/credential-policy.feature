Feature: Credential policy
  Passwords are stored with PBKDF2-HMAC-SHA256 at 600 000 iterations, must be
  at least 12 characters and not common, repeated login failures lock the
  email, a password change or reset ends every session, and a login with an
  unknown email costs the same work as any other login.

  @unit @REQ-1
  Scenario: A new password is hashed with 600 000 iterations
    Given the password hasher with its default settings
    When a password is hashed
    Then the stored hash starts with the iteration count 600000

  @unit @REQ-2
  Scenario: A login upgrades a legacy hash
    Given an active account whose password hash uses 100000 iterations
    When the user logs in with the correct password
    Then the login succeeds
    And the stored password hash uses 600000 iterations
    And the new hash verifies the same password

  @unit @REQ-3
  Scenario: A login keeps a current hash
    Given an active account whose password hash uses 600000 iterations
    When the user logs in with the correct password
    Then the login succeeds
    And the stored password hash is unchanged

  @unit @REQ-4
  Scenario Outline: A password shorter than 12 characters is rejected
    When a user tries to <action> with the password "Abcdefgh-12"
    Then the request is rejected with "Password must be at least 12 characters."
    And no password hash is stored

    Examples:
      | action                       |
      | register                     |
      | change the password          |
      | reset the password           |

  @unit @REQ-4
  Scenario: A 12-character password is accepted at registration
    When a user registers with the password "Abcdefgh-123"
    Then the registration succeeds

  @unit @REQ-5
  Scenario Outline: A common password is rejected
    When a user tries to <action> with the password "PASSWORD1234"
    Then the request is rejected with "This password is too common. Choose a different password."

    Examples:
      | action                       |
      | register                     |
      | change the password          |
      | reset the password           |

  @unit @REQ-6 @REQ-7
  Scenario: Five failures lock the email
    Given an active account
    And the user has failed to log in 5 times within 15 minutes
    When the user logs in with the correct password
    Then the login is rejected with "Too many failed sign-in attempts. Try again later."
    And no tokens are issued

  @unit @REQ-6
  Scenario: Failures outside the window do not lock the email
    Given an active account
    And the user has failed to log in 4 times
    And 16 minutes have passed
    And the user has failed to log in 1 more time
    When the user logs in with the correct password
    Then the login succeeds

  @unit @REQ-8
  Scenario: The lock ends after 15 minutes
    Given an active account whose email is locked
    And 15 minutes have passed since the lock
    When the user logs in with the correct password
    Then the login succeeds

  @unit @REQ-9
  Scenario: A successful login resets the failure count
    Given an active account
    And the user has failed to log in 4 times within 15 minutes
    And the user has logged in with the correct password
    And the user has failed to log in 4 more times within 15 minutes
    When the user logs in with the correct password
    Then the login succeeds

  @unit @REQ-10
  Scenario: An unknown email is locked the same way
    Given no account exists for "nobody@example.com"
    And 5 logins for "nobody@example.com" have failed within 15 minutes
    When a login for "nobody@example.com" is attempted
    Then the login is rejected with "Too many failed sign-in attempts. Try again later."

  @unit @REQ-11
  Scenario: A password reset revokes every session of the user
    Given an active account with two active refresh tokens
    And another account with one active refresh token
    And a valid password reset token for the first account
    When the user resets the password to "Correct-Horse-42"
    Then both refresh tokens of the first account are revoked
    And the refresh token of the other account stays active

  @unit @REQ-12
  Scenario: A password change revokes every session of the user
    Given an active account with two active refresh tokens
    When the user changes the password with the correct current password to "Correct-Horse-42"
    Then both refresh tokens of the account are revoked

  @unit @REQ-13
  Scenario: A rejected password change keeps the sessions
    Given an active account with two active refresh tokens
    When the user changes the password with a wrong current password
    Then the change is rejected
    And both refresh tokens of the account stay active

  @unit @REQ-13
  Scenario: A rejected password reset keeps the sessions
    Given an active account with one active refresh token
    When a password reset is attempted with an unknown reset token
    Then the reset is rejected
    And the refresh token of the account stays active

  @unit @REQ-14 @REQ-16
  Scenario: A login with an unknown email does the same hashing work
    Given no account exists for "nobody@example.com"
    When a login for "nobody@example.com" is attempted
    Then exactly one password verification runs against the dummy hash
    And the login is rejected with "Invalid email or password."

  @unit @REQ-15 @REQ-16
  Scenario: A login for an inactive account does the same hashing work
    Given an inactive account
    When the user logs in with the correct password
    Then exactly one password verification runs against the stored hash
    And the login is rejected with "Invalid email or password."

  @unit @REQ-16
  Scenario: A wrong password gives the same answer as an unknown email
    Given an active account
    When the user logs in with a wrong password
    Then exactly one password verification runs against the stored hash
    And the login is rejected with "Invalid email or password."
