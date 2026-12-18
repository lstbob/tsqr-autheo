-- TSQR Autheo - Community membership projection (additive, idempotent)
\connect tsqr_autheo

CREATE TABLE IF NOT EXISTS community_memberships (
    user_id       UUID        NOT NULL,
    community_id  INTEGER     NOT NULL CHECK (community_id > 0),
    joined_at     TIMESTAMPTZ NOT NULL,
    left_at       TIMESTAMPTZ NULL,
    PRIMARY KEY (user_id, community_id)
);

CREATE INDEX IF NOT EXISTS ix_community_memberships_active
    ON community_memberships (user_id, joined_at DESC) WHERE left_at IS NULL;

CREATE TABLE IF NOT EXISTS processed_integration_events (
    event_id      UUID        NOT NULL,
    consumer      TEXT        NOT NULL,
    processed_at  TIMESTAMPTZ NOT NULL DEFAULT now(),
    PRIMARY KEY (event_id, consumer)
);
