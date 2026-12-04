Feature: Password policy
  One password policy applies to registration, password change and password reset.
  A password has 12 to 128 characters and is not on the common-password block-list.

  @unit @REQ-4
  Scenario Outline: A short password is rejected
    When a user tries to <action> with a password of 11 characters
    Then the request is rejected with "Password must be at least 12 characters."
    And nothing is saved

    Examples:
      | action                |
      | register              |
      | change the password   |
      | reset the password    |

  @unit @REQ-4
  Scenario: A password of exactly 12 characters is accepted
    When the password policy checks a password of 12 characters that is not on the block-list
    Then the password is accepted

  @unit @REQ-5
  Scenario: A password of more than 128 characters is rejected
    When the password policy checks a password of 129 characters
    Then the password is rejected with "Password must be at most 128 characters."

  @unit @REQ-6
  Scenario: A common password is rejected without regard to case
    When a user tries to register with the password "Password1234"
    Then the request is rejected with "Password is too common. Choose a different password."
    And nothing is saved
