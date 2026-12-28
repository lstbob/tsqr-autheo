#!/usr/bin/env bash
# Compares the emails of the confirmed autheo users with identity's user_profiles.
# Prints the id of each user whose email is missing or different (never the email).
# Exits 1 if any id was printed. Reads both databases; writes only temporary tables.
# Requires AUTHEO_DATABASE_URL and IDENTITY_DATABASE_URL (libpq connection URIs).
# To keep passwords out of the process list, leave them out of the URIs and set
# AUTHEO_DATABASE_PASSWORD and IDENTITY_DATABASE_PASSWORD (or use ~/.pgpass).
set -euo pipefail

: "${AUTHEO_DATABASE_URL:?AUTHEO_DATABASE_URL is required}"
: "${IDENTITY_DATABASE_URL:?IDENTITY_DATABASE_URL is required}"

profiles="$(mktemp)"
trap 'rm -f "$profiles"' EXIT

PGPASSWORD="${IDENTITY_DATABASE_PASSWORD:-${PGPASSWORD:-}}" psql "$IDENTITY_DATABASE_URL" -v ON_ERROR_STOP=1 -c "\copy (
  SELECT Id, lower(btrim(Email)) FROM user_profiles
) TO '$profiles' WITH (FORMAT csv)"

PGPASSWORD="${AUTHEO_DATABASE_PASSWORD:-${PGPASSWORD:-}}" psql "$AUTHEO_DATABASE_URL" -v ON_ERROR_STOP=1 -X -q -t -A <<SQL | {
BEGIN;
CREATE TEMP TABLE identity_profiles (id UUID PRIMARY KEY, email TEXT) ON COMMIT DROP;
\copy identity_profiles FROM '$profiles' WITH (FORMAT csv)
SELECT CASE WHEN p.id IS NULL THEN 'missing ' ELSE 'different ' END || u.Id
FROM Users u
LEFT JOIN identity_profiles p ON p.id = u.Id
WHERE u.IsEmailConfirmed AND p.email IS DISTINCT FROM lower(btrim(u.Email))
ORDER BY u.Id;
SELECT 'total ' || COUNT(*) FROM Users WHERE IsEmailConfirmed;
COMMIT;
SQL
  mismatches=0
  total=""
  while IFS= read -r line; do
    case "$line" in
      total\ *) total="${line#total }" ;;
      missing\ *|different\ *) echo "$line"; mismatches=$((mismatches + 1)) ;;
    esac
  done
  if [ "$mismatches" -gt 0 ]; then
    exit 1
  fi
  [ -n "$total" ] || { echo "comparison query failed" >&2; exit 2; }
  echo "all $total confirmed users match"
}
