# Requirements

- REQ-1 (ubiquitous): The autheo image shall run its main process with a user id that is not 0 when you start it without the --user option.
- REQ-2 (event): When the autheo image starts without root, the autheo service shall answer HTTP status 200 on its health endpoint.
- REQ-3 (ubiquitous): The autheo image shall pass the autheo e2e suite when it runs as a non-root user.
