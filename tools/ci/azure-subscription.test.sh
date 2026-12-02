#!/usr/bin/env bash
# Tests tools/ci/azure-subscription.sh (issue #654): which Azure subscription a deploy uses. Each case runs the script
# with a stub `az` that answers `az account list` from $FAKE_ACCOUNTS, so no Azure is needed. The workflows that call
# it never run on a PR, so this test is the proof of the choice.
# Usage: tools/ci/azure-subscription.test.sh   (from the repo root, or anywhere in the repo; exit 0 = all pass)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

here=$(cd "$(dirname "$0")" && pwd)
script="$here/azure-subscription.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
failures=0

[ -f "$script" ] || { echo "FAIL  $script is missing"; exit 1; }

# Stub: `az account list` prints $FAKE_ACCOUNTS (id<TAB>state lines), or fails when FAKE_AZ_FAILS is set.
mkdir -p "$work/bin"
cat > "$work/bin/az" <<'EOF'
#!/usr/bin/env bash
if [ -n "${FAKE_AZ_FAILS:-}" ]; then
  echo "ERROR: fake az failure" >&2
  exit 1
fi
printf '%b' "$FAKE_ACCOUNTS"
EOF
chmod +x "$work/bin/az"

# expect_subscription <label> <expected output> <expected exit code> <accounts> <explicit input> <list>
expect_subscription() {
  local label=$1 want_out=$2 want_status=$3 accounts=$4 out status
  shift 4
  out=$(PATH="$work/bin:$PATH" FAKE_ACCOUNTS="$accounts" bash "$script" "$@" 2>&1)
  status=$?
  if [ "$out" = "$want_out" ] && [ "$status" -eq "$want_status" ]; then
    pass "$label"
  else
    fail "$label"
    test_report_got "$script" "$@"
    echo "      expected: $want_out (exit $want_status)"
    echo "      got:      $out (exit $status)"
  fi
}

a=aaaaaaaa-0000-0000-0000-000000000001
b=bbbbbbbb-0000-0000-0000-000000000002
c=cccccccc-0000-0000-0000-000000000003

expect_subscription "the first subscription in the list is used when it is Enabled" "$a" 0 \
  "$a\tEnabled\n$b\tEnabled\n" "" "$a,$b"
expect_subscription "a Disabled one (credit used up) is skipped for the next Enabled one" "$b" 0 \
  "$a\tDisabled\n$b\tEnabled\n" "" "$a,$b"
expect_subscription "the list's order wins, not the order az lists them in" "$b" 0 \
  "$a\tEnabled\n$b\tEnabled\n" "" "$b,$a"
expect_subscription "one the deploy identity has no role on is skipped" "$b" 0 \
  "$b\tEnabled\n" "" "$a,$b"
expect_subscription "spaces around the commas are allowed" "$b" 0 \
  "$a\tDisabled\n$b\tEnabled\n" "" "$a , $b"
expect_subscription "with none Enabled the run fails and lists what it saw" \
  "::error::No Enabled subscription in AZURE_SUBSCRIPTION_IDS: $a Disabled, $b Warned, $c not visible to the deploy identity" 1 \
  "$a\tDisabled\n$b\tWarned\n" "" "$a,$b,$c"
expect_subscription "an explicit subscription input wins over the list" "$c" 0 \
  "$a\tEnabled\n" "$c" "$a"
expect_subscription "an explicit input needs no list" "$c" 0 \
  "" "$c" ""
expect_subscription "with no input and an empty list the run fails and says what to set" \
  "::error::No subscription to deploy to: set the repository variable AZURE_SUBSCRIPTION_IDS or give the subscription input" 1 \
  "" "" ""

out=$(PATH="$work/bin:$PATH" FAKE_AZ_FAILS=1 FAKE_ACCOUNTS="" bash "$script" "" "$a" 2>&1)
status=$?
if [ "$status" -ne 0 ] && [[ $out == *"fake az failure"* ]]; then
  echo "PASS  when az account list fails, the run fails with az's error"
else
  echo "FAIL  when az account list fails, the run fails with az's error"
  echo "      got: $out (exit $status)"
  failures=$((failures + 1))
fi

[ "$failures" -eq 0 ]
