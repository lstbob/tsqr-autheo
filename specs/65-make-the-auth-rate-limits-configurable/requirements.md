# Requirements

- REQ-1 (unwanted): If the RateLimiting:Login section is missing, then the autheo service shall allow 5 login requests per 60 seconds for each client address.
- REQ-2 (unwanted): If the RateLimiting:ForgotPassword section is missing, then the autheo service shall allow 3 forgot-password requests per 60 seconds for each client address.
- REQ-3 (unwanted): If the RateLimiting:Register section is missing, then the autheo service shall allow 5 register requests per 3600 seconds for each client address.
- REQ-4 (event): When a RateLimiting permit limit and window are configured for an auth policy, the autheo service shall apply the configured permit limit and window to that policy instead of the default.
- REQ-5 (unwanted): If a configured RateLimiting PermitLimit or WindowSeconds value is not greater than 0, then the autheo service shall fail to start.
- REQ-6 (ubiquitous): The autheo service shall partition each auth rate limit by the client IP address.
