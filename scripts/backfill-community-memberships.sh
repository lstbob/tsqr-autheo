#!/usr/bin/env bash
# Imports the linked tool-library member accounts into autheo's community_memberships.
# Re-runnable: rows that already exist (including rows changed by events) are left alone.
# Requires TOOL_LIB_DATABASE_URL and AUTHEO_DATABASE_URL (libpq connection URIs).
set -euo pipefail

: "${TOOL_LIB_DATABASE_URL:?TOOL_LIB_DATABASE_URL is required}"
: "${AUTHEO_DATABASE_URL:?AUTHEO_DATABASE_URL is required}"

rows="$(mktemp)"
trap 'rm -f "$rows"' EXIT

psql "$TOOL_LIB_DATABASE_URL" -v ON_ERROR_STOP=1 -c "\copy (
  SELECT ma.AuthSubject, m.CommunityId, COALESCE(m.StartDate::timestamptz, 'epoch'::timestamptz)
  FROM MemberAccounts ma
  JOIN Members m ON m.Id = ma.MemberId
  WHERE m.CommunityId IS NOT NULL AND m.CommunityId > 0
) TO '$rows' WITH (FORMAT csv)"

psql "$AUTHEO_DATABASE_URL" -v ON_ERROR_STOP=1 <<SQL
BEGIN;
CREATE TEMP TABLE community_membership_import (
    user_id UUID NOT NULL,
    community_id INTEGER NOT NULL,
    joined_at TIMESTAMPTZ NOT NULL
) ON COMMIT DROP;
\copy community_membership_import FROM '$rows' WITH (FORMAT csv)
INSERT INTO community_memberships (user_id, community_id, joined_at, left_at)
SELECT user_id, community_id, MIN(joined_at), NULL
FROM community_membership_import
GROUP BY user_id, community_id
ON CONFLICT (user_id, community_id) DO NOTHING;
COMMIT;
SQL
