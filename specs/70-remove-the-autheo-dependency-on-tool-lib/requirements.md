# Requirements

- REQ-1 (event): When the autheo service issues an access token at login or refresh, the autheo service shall set the community_id claim to the community of the active membership of the subject in the local community membership projection.
- REQ-2 (ubiquitous): The autheo service shall issue login and refresh tokens without any call to the tool library.
- REQ-3 (ubiquitous): The autheo service shall register no HTTP client and bind no configuration section for the tool library.
- REQ-4 (event): When the autheo service handles a MemberJoinedCommunity event, the autheo service shall record the subject as an active member of the event's community in the projection.
- REQ-5 (event): When the autheo service handles a MemberLeftCommunity event, the autheo service shall mark the membership of the subject in the event's community as left, so that the next access token carries no community_id for that community.
- REQ-6 (unwanted): If the autheo service handles an integration event whose event id it has already processed, then the autheo service shall leave the projection unchanged.
- REQ-7 (unwanted): If the subject has no active membership in the projection, then the autheo service shall issue the access token without a community_id claim.
- REQ-8 (unwanted): If a membership event occurred before the last applied change for the same subject and community, then the autheo service shall leave that membership unchanged.
- REQ-9 (state): While a subject has more than one active membership, the autheo service shall set the community_id claim to the community of the most recently joined membership.
- REQ-10 (unwanted): If a membership event has no subject or no positive community id, then the autheo service shall record the event as processed without changing the projection.
- REQ-11 (ubiquitous): The autheo service shall provide an init script that creates the community membership projection and processed integration event tables and that can run more than once without error.
- REQ-12 (ubiquitous): The autheo service shall provide a re-runnable backfill that imports the linked tool-library member accounts into the projection without overwriting rows that events already changed.
