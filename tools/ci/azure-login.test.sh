#!/usr/bin/env bash
# Tests tools/ci/azure-login.sh (issue #1387): logs in to one subscription with the identity that the environment
# variable AZURE_CLIENT_IDS maps to it, with GitHub's OpenID Connect token. Each case runs the script with a stub
# `curl` (the token request) and a stub `az` (the log-in), so no GitHub or Azure is needed. The workflows that call it
# never run on a PR, so this test is the proof of the log-in.
# Usage: tools/ci/azure-login.test.sh   (from the repo root, or anywhere in the repo; exit 0 = all pass)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

here=$(cd "$(dirname "$0")" && pwd)
script="$here/azure-login.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
failures=0

[ -f "$script" ] || { echo "FAIL  $script is missing"; exit 1; }

# Stub curl: prints a token answer, or fails when FAKE_CURL_FAILS is set. Its arguments go to $work/curl.
# Stub az: logs its arguments to $work/az, and fails when FAKE_AZ_FAILS is set.
mkdir -p "$work/bin"
cat > "$work/bin/curl" <<'EOF'
#!/usr/bin/env bash
printf '%s\n' "$*" > "$WORK/curl"
[ -z "${FAKE_CURL_FAILS:-}" ] || { echo "curl: (22) The requested URL returned error: 403" >&2; exit 22; }
echo '{"count":1,"value":"github-token"}'
EOF
cat > "$work/bin/az" <<'EOF'
#!/usr/bin/env bash
printf '%s\n' "$*" > "$WORK/az"
[ -z "${FAKE_AZ_FAILS:-}" ] || { echo "ERROR: AADSTS700016: Application not found" >&2; exit 1; }
EOF
chmod +x "$work/bin/curl" "$work/bin/az"

a=aaaaaaaa-0000-0000-0000-000000000001
b=bbbbbbbb-0000-0000-0000-000000000002
ca=11111111-0000-0000-0000-00000000000a
cb=22222222-0000-0000-0000-00000000000b
tenant=tttttttt-0000-0000-0000-000000000000

# run <subscription> [VAR=value...]: output in $out, exit code in $status
run() {
  local id=$1
  shift
  rm -f "$work/curl" "$work/az"
  out=$(env WORK="$work" PATH="$work/bin:$PATH" AZURE_CLIENT_IDS="$a=$ca, $b=$cb" AZURE_TENANT_ID="$tenant" \
    ACTIONS_ID_TOKEN_REQUEST_URL="https://token.example/?x=1" ACTIONS_ID_TOKEN_REQUEST_TOKEN=request-token \
    "$@" bash "$script" "$id" 2>&1)
  status=$?
}
test_report_captured() {
  test_report_tail output "$out"
  test_report_tail az "$(cat "$work/az" 2>/dev/null)"
}
logged_in_with() { grep -qF -- "--username $1 --tenant $tenant --federated-token github-token" "$work/az"; }

run "$b"
expect "a mapped subscription logs in with its own identity" bash -c '[ "$1" -eq 0 ]' _ "$status"
expect "the log-in uses the identity mapped to that subscription, the tenant and GitHub's token" logged_in_with "$cb"
expect "the log-in is a service principal with no subscription of its own" \
  grep -qE -- "^login --service-principal .*--allow-no-subscriptions" "$work/az"
expect "the token is asked for the Azure audience with the request token" \
  bash -c 'grep -qF "audience=api://AzureADTokenExchange" "$1" && grep -qF "Authorization: bearer request-token" "$1"' _ "$work/curl"

run "$a"
expect "the first subscription logs in with its own identity" logged_in_with "$ca"

run "cccccccc-0000-0000-0000-000000000003"
expect "a subscription with no identity in AZURE_CLIENT_IDS exits 3 and names it" \
  bash -c '[ "$1" -eq 3 ] && grep -qF "no identity for cccccccc-0000-0000-0000-000000000003 in AZURE_CLIENT_IDS" <<<"$2"' _ "$status" "$out"
expect "it doesn't try to log in without an identity" bash -c '[ ! -f "$1" ]' _ "$work/az"

run "$a" FAKE_AZ_FAILS=1
expect "a failed log-in exits 1 with az's error" \
  bash -c '[ "$1" -eq 1 ] && grep -qF "AADSTS700016" <<<"$2"' _ "$status" "$out"

run "$a" FAKE_CURL_FAILS=1
expect "a failed token request exits 1 and doesn't log in" \
  bash -c '[ "$1" -eq 1 ] && [ ! -f "$2" ]' _ "$status" "$work/az"

run "$a" ACTIONS_ID_TOKEN_REQUEST_URL=
expect "without a token URL it exits 1 and says the job needs id-token: write" \
  bash -c '[ "$1" -eq 1 ] && grep -qF "id-token: write" <<<"$2"' _ "$status" "$out"

run "$a" AZURE_TENANT_ID=
expect "without a tenant it exits 1 and says to set AZURE_TENANT_ID" \
  bash -c '[ "$1" -eq 1 ] && grep -qF "AZURE_TENANT_ID" <<<"$2"' _ "$status" "$out"

exit $(( failures > 0 ))
