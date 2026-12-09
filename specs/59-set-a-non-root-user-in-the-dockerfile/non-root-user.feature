Feature: Non-root runtime user
  The autheo image runs as the built-in app user and not as root.

  @unit @REQ-1
  Scenario: The runtime stage sets a non-root user before the entrypoint
    Given the Dockerfile of the autheo service
    When I read the runtime stage
    Then the stage sets the user to "$APP_UID" before the ENTRYPOINT instruction
    And the user is not root and not uid 0

  @api @REQ-2
  Scenario: The service answers on its health endpoint when it runs without root
    Given the autheo service runs from the image as the app user
    When I send a GET request to "/api/auth/health"
    Then the response status is 200

  @api @REQ-3
  Scenario: The e2e smoke check still passes with the non-root image
    Given the autheo service runs from the image as the app user
    When I send a GET request to "/api/auth/health"
    Then the response status is 200
