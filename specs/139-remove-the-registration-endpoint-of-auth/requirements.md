# Requirements

- REQ-1 (ubiquitous): The autheo service shall expose no route for POST /api/auth/register.
- REQ-2 (event): When the autheo service handles a UserRegistered event that creates an account, the autheo service shall store an unconfirmed Regular account and send one registration link to its email.
- REQ-3 (event): When a user sets a password with the registration link, the autheo service shall confirm the account and accept a sign-in with that email and password.
- REQ-4 (event): When a forgot-password request names an unconfirmed account whose registration has not expired, the autheo service shall send a new registration link.
- REQ-5 (event): When a person registers through the gateway, the autheo service shall send a registration link to the email of the person.
- REQ-6 (event): When a person sets the first password with the registration link sent after a registration through the gateway, the autheo service shall accept a sign-in with that email and password.
- REQ-7 (ubiquitous): The autheo service shall define rate-limit policies for login and forgot-password only.
