# Requirements

- REQ-1 (event): When a caller sends GET /internal/users/roles with the configured X-Internal-Api-Key, the autheo service shall return one page of the users whose stored role is not Regular.
- REQ-2 (unwanted): If a request to GET /internal/users/roles has no X-Internal-Api-Key header or a wrong key, then the autheo service shall answer 403 and return no user data.
- REQ-3 (unwanted): If no internal API key is configured, then the autheo service shall reject every request to GET /internal/users/roles.
- REQ-4 (ubiquitous): The autheo service shall return for each listed user only the sub and the role name.
- REQ-5 (event): When a caller requests a page with page and pageSize, the autheo service shall return that page in the order of sub together with the total count, so that the pages do not overlap and together cover every non-Regular user.
- REQ-6 (unwanted): If the page is less than 1 or the pageSize is outside 1 to 500, then the autheo service shall answer 400.
- REQ-7 (ubiquitous): The autheo service shall route the role listing at /internal/users/roles, outside the /api prefix.
