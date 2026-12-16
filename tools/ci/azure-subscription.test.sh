#!/usr/bin/env bash
# Tests tools/ci/azure-subscription.sh (issues #654, #1387): which Azure subscription a deploy uses, logged in with that
# subscription's own identity. Each case runs the script with a stub `curl` (GitHub's token) and a stub `az` that
# answers `az login` and `az account list` from $FAKE_ACCOUNTS, so no Azure is needed. The workflows that call it
# never run on a PR, so this test is the proof of the choice.
# Usage: tools/ci/azure-subscription.test.sh   (from the repo root, or anywhere in the repo; exit 0 = all pass)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

here=$(cd "$(dirname "$0")" && pwd)
script="$here/azure-subscription.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
failures=0

[ -f "$script" ] || { echo "FAIL  $script is missing"; exit 1; }

# Stub curl: GitHub's token answer.
# Stub az: `az login … --username <client> …` fails for a client id in $FAKE_LOGIN_FAILS and is logged to $work/logins;
# `az account list` prints $FAKE_ACCOUNTS (id<TAB>state lines), or fails when FAKE_AZ_FAILS is set.
mkdir -p "$work/bin"
cat > "$work/bin/curl" <<'EOF'
#!/usr/bin/env bash
echo '{"value":"github-token"}'
EOF
cat > "$work/bin/az" <<'EOF'
#!/usr/bin/env bash
case "$1" in
  login)
    client=$(sed -n 's/.*--username \([^ ]*\).*/\1/p' <<<"$*")
    echo "$client" >> "$WORK/logins"
    [[ " ${FAKE_LOGIN_FAILS:-} " != *" $client "* ]] || { echo "ERROR: AADSTS700016: Application with identifier '$client' was not found" >&2; exit 1; }
    ;;
  account)
    if [ -n "${FAKE_AZ_FAILS:-}" ]; then
      echo "ERROR: fake az failure" >&2
      exit 1
    fi
    printf '%b' "$FAKE_ACCOUNTS"
    ;;
esac
EOF
chmod +x "$work/bin/az" "$work/bin/curl"

a=aaaaaaaa-0000-0000-0000-000000000001
b=bbbbbbbb-0000-0000-0000-000000000002
c=cccccccc-0000-0000-0000-000000000003
ca=11111111-0000-0000-0000-00000000000a
cb=22222222-0000-0000-0000-00000000000b
cc=33333333-0000-0000-0000-00000000000c
identities="$a=$ca,$b=$cb,$c=$cc"

# run_script <accounts> <explicit input> <list> [VAR=value...]: output in $out, exit code in $status
run_script() {
  local accounts=$1 input=$2 list=$3
  shift 3
  rm -f "$work/logins"
  out=$(env WORK="$work" PATH="$work/bin:$PATH" FAKE_ACCOUNTS="$accounts" AZURE_CLIENT_IDS="$identities" \
    AZURE_TENANT_ID=tenant ACTIONS_ID_TOKEN_REQUEST_URL="https://token.example/?x=1" ACTIONS_ID_TOKEN_REQUEST_TOKEN=t \
    "$@" bash "$script" "$input" "$list" 2>&1)
  status=$?
}

# expect_subscription <label> <expected output> <expected exit code> <accounts> <explicit input> <list> [VAR=value...]
expect_subscription() {
  local label=$1 want_out=$2 want_status=$3
  shift 3
  run_script "$@"
  if [ "$out" = "$want_out" ] && [ "$status" -eq "$want_status" ]; then
    pass "$label"
  else
    fail "$label"
    test_report_got "$script" "$@"
    echo "      expected: $want_out (exit $want_status)"
    echo "      got:      $out (exit $status)"
  fi
}
logins() { tr '\n' ' ' < "$work/logins" 2>/dev/null; }

expect_subscription "the first subscription in the list is used when it is Enabled" "$a" 0 \
  "$a\tEnabled\n$b\tEnabled\n" "" "$a,$b"
expect_subscription "a Disabled one (credit used up) is skipped for the next Enabled one" "$b" 0 \
  "$a\tDisabled\n$b\tEnabled\n" "" "$a,$b"
expect_subscription "a Warned one (credit expired, read-only) is skipped for the next Enabled one" "$b" 0 \
  "$a\tWarned\n$b\tEnabled\n" "" "$a,$b"
expect_subscription "the list's order wins, not the order az lists them in" "$b" 0 \
  "$a\tEnabled\n$b\tEnabled\n" "" "$b,$a"
expect_subscription "one the deploy identity has no role on is skipped" "$b" 0 \
  "$b\tEnabled\n" "" "$a,$b"
expect_subscription "spaces around the commas are allowed" "$b" 0 \
  "$a\tDisabled\n$b\tEnabled\n" "" "$a , $b"

# Each subscription is checked with its own identity (#1387)
run_script "$a\tDisabled\n$b\tEnabled\n" "" "$a,$b"
expect "each subscription is checked after a log-in with its own identity, in the list's order" \
  bash -c '[ "$1" = "$2 $3 " ]' _ "$(logins)" "$ca" "$cb"
expect_subscription "a subscription whose identity can't log in is skipped for the next one" "$b" 0 \
  "$a\tEnabled\n$b\tEnabled\n" "" "$a,$b" FAKE_LOGIN_FAILS="$ca"
expect_subscription "a subscription with no identity in AZURE_CLIENT_IDS is skipped for the next one" "$b" 0 \
  "$a\tEnabled\n$b\tEnabled\n" "" "$a,$b" AZURE_CLIENT_IDS="$b=$cb"

expect_subscription "with none Enabled the run fails and lists what it saw" \
  "::error::No Enabled subscription in AZURE_SUBSCRIPTION_IDS: $a Disabled, $b Warned, $c not visible to the deploy identity" 1 \
  "$a\tDisabled\n$b\tWarned\n" "" "$a,$b,$c"
run_script "$a\tEnabled\n" "" "$a,$b" FAKE_LOGIN_FAILS="$ca" AZURE_CLIENT_IDS="$a=$ca"
expect "with none left the error names a failed log-in and a missing identity" \
  bash -c '[ "$1" -eq 1 ] && grep -qF "::error::No Enabled subscription in AZURE_SUBSCRIPTION_IDS: $3 the deploy identity can'"'"'t log in, $4 no identity in AZURE_CLIENT_IDS" <<<"$2"' \
  _ "$status" "$out" "$a" "$b"

expect_subscription "an explicit subscription input wins over the list" "$c" 0 \
  "$a\tEnabled\n" "$c" "$a"
expect_subscription "an explicit input needs no list" "$c" 0 \
  "" "$c" ""
run_script "" "$c" ""
expect "an explicit input logs in with that subscription's identity" bash -c '[ "$1" = "$2 " ]' _ "$(logins)" "$cc"
run_script "" "$c" "" FAKE_LOGIN_FAILS="$cc"
expect "an explicit input whose identity can't log in fails the run" bash -c '[ "$1" -ne 0 ]' _ "$status"
expect_subscription "with no input and an empty list the run fails and says what to set" \
  "::error::No subscription to deploy to: set the repository variable AZURE_SUBSCRIPTION_IDS or give the subscription input" 1 \
  "" "" ""

run_script "" "" "$a" FAKE_AZ_FAILS=1
expect "when az account list fails, the run fails with az's error" \
  bash -c '[ "$1" -ne 0 ] && grep -qF "fake az failure" <<<"$2"' _ "$status" "$out"

exit $(( failures > 0 ))
