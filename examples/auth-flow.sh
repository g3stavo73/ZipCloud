#!/usr/bin/env bash
# End-to-end development auth example: login, JWT claims, authorized call,
# refresh-token rotation and logout. Start the control plane with
# ZIPCLOUD_ALLOW_DEV_LOGIN=true before running this script.
set -euo pipefail

API="${ZIPCLOUD_API:-http://localhost:5080}"
API="${API%/}"
EMAIL="${ZIPCLOUD_DEV_EMAIL:-operator@example.com}"
NAME="${ZIPCLOUD_DEV_NAME:-Operator}"

for command in curl jq python3; do
  command -v "$command" >/dev/null || {
    echo "Missing required command: $command" >&2
    exit 1
  }
done

COOKIE_JAR="$(mktemp)"
trap 'rm -f "$COOKIE_JAR"' EXIT

decode_jwt_part() {
  python3 - "$1" <<'PY'
import base64
import json
import sys

part = sys.argv[1]
part += "=" * (-len(part) % 4)
print(json.dumps(json.loads(base64.urlsafe_b64decode(part)), indent=2))
PY
}

echo "== 1. Sign in with a development identity =="
login="$(
  curl -fsS -c "$COOKIE_JAR" \
    -H "Content-Type: application/json" \
    -d "$(jq -nc --arg email "$EMAIL" --arg name "$NAME" '{email: $email, name: $name}')" \
    "$API/auth/dev-login"
)"
access_token="$(jq -er '.accessToken' <<<"$login")"
user_email="$(jq -er '.user.email' <<<"$login")"
echo "Signed in as $user_email"
echo "Refresh cookie stored in the HttpOnly cookie jar (not in browser storage)."

echo
echo "== 2. Inspect the JWT =="
echo "Header:"
decode_jwt_part "$(cut -d. -f1 <<<"$access_token")"
echo "Payload:"
decode_jwt_part "$(cut -d. -f2 <<<"$access_token")"

echo
echo "== 3. Call a protected endpoint with the access token =="
curl -fsS -H "Authorization: Bearer $access_token" "$API/auth/me" | jq .
machines="$(curl -fsS -H "Authorization: Bearer $access_token" "$API/machines")"
echo "Protected /machines returned $(jq 'length' <<<"$machines") allocation(s)."

echo
echo "== 4. Rotate the refresh token =="
refreshed="$(
  curl -fsS -b "$COOKIE_JAR" -c "$COOKIE_JAR" -X POST "$API/auth/refresh"
)"
rotated_token="$(jq -er '.accessToken' <<<"$refreshed")"
if [ "$rotated_token" = "$access_token" ]; then
  echo "Refresh did not issue a new access token." >&2
  exit 1
fi
echo "New access token issued; the previous refresh token is now revoked."
curl -fsS -H "Authorization: Bearer $rotated_token" "$API/auth/me" | jq -r '"New token works for " + .email'

echo
echo "== 5. Sign out and prove the refresh token is revoked =="
curl -fsS -b "$COOKIE_JAR" -c "$COOKIE_JAR" -X POST "$API/auth/logout" -o /dev/null
status="$(curl -sS -o /dev/null -w '%{http_code}' -b "$COOKIE_JAR" -X POST "$API/auth/refresh" || true)"
if [ "$status" != "401" ]; then
  echo "Expected 401 after logout, got $status." >&2
  exit 1
fi
echo "Refresh after logout returned 401 as expected."
echo
echo "Auth flow complete."
