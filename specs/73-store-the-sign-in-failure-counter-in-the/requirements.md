# Requirements

- REQ-1 (event): When a sign-in attempt is counted, the autheo service shall store the failure counter for the normalised email key in the login_attempts table of the autheo database, independent of the request transaction.
- REQ-2 (state): While an email is locked in the login_attempts table, the autheo service shall refuse every sign-in for that email with 'Too many failed sign-in attempts. Try again later.', also on an autheo instance that started after the lock.
- REQ-3 (event): When parallel sign-in attempts for one email arrive on several autheo instances that share one database, the autheo service shall admit exactly MaxFailedAttempts of them before the lock.
- REQ-4 (ubiquitous): The autheo service shall lock an unknown email after the same number of failed sign-ins and with the same status and message as a known email.
- REQ-5 (event): When a sign-in succeeds, the autheo service shall delete the login_attempts row of that email.
- REQ-6 (ubiquitous): The autheo service shall use the trimmed lower-case email as the login_attempts key.
- REQ-7 (event): When an attempt arrives after the FailureWindow has passed since the window start of an unlocked email, the autheo service shall start a new count at 1.
- REQ-8 (event): When an attempt arrives after the LockoutDuration of a lock has passed, the autheo service shall admit the attempt.
- REQ-9 (event): When the clean-up runs, the autheo service shall delete the login_attempts rows whose lock has expired and whose FailureWindow has passed.
- REQ-10 (ubiquitous): The autheo service shall resolve ILoginAttemptTracker in the WebApi as the database-backed DapperLoginAttemptTracker.
