@e2e
Feature: Service health
  The gateway routes the health check to this service.

  @api @REQ-1 @REQ-2 @REQ-3
  Scenario: The service is healthy
    When I send a GET request to "/api/auth/health"
    Then the response status is 200
