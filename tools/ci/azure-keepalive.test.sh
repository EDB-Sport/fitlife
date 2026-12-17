#!/usr/bin/env bash
# Tests tools/ci/azure-keepalive.sh: the group is kept up in the first Enabled subscription of AZURE_SUBSCRIPTION_IDS
# whose credit isn't used up, and deleted in every other one. Each case runs the script with stub `az` and `curl`, so no Azure is needed. The
# workflow never runs on a PR, so this test is the proof of the loop.
# Usage: tools/ci/azure-keepalive.test.sh   (from the repo root, or anywhere in the repo; exit 0 = all pass)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

here=$(cd "$(dirname "$0")" && pwd)
script="$here/azure-keepalive.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
failures=0

[ -f "$script" ] || { echo "FAIL  $script is missing"; exit 1; }

# Stub az: `az login … --username <client>` is logged to $FAKE/logins and fails for a client id in $FAKE_LOGIN_FAILS.
# `az account list` prints $FAKE_ACCOUNTS (id<TAB>state lines). `az account set` makes a subscription the current one;
# $FAKE/<id>.state is that subscription's group state (no file: the group is missing). Starts and stops are logged to
# $FAKE/calls as "start <id>" and "delete <id>". `az rest` (the cost query) prints $FAKE/<id>.spent, or fails when
# $FAKE/<id>.costfail exists. Stub curl: GitHub's token answer, and /health fails when
# $FAKE/<current id>.unhealthy exists.
mkdir -p "$work/bin"
cat > "$work/bin/az" <<'STUB'
#!/usr/bin/env bash
current=$(cat "$FAKE/current" 2>/dev/null)
case "$1 $2" in
  "login --service-principal")
    client=$(sed -n 's/.*--username \([^ ]*\).*/\1/p' <<<"$*"); echo "$client" >> "$FAKE/logins"
    [[ " ${FAKE_LOGIN_FAILS:-} " != *" $client "* ]] || { echo "ERROR: AADSTS700016: $client not found" >&2; exit 1; } ;;
  "account list") printf '%b' "$FAKE_ACCOUNTS" ;;
  "account set") echo "$4" > "$FAKE/current" ;;
  "container show")
    [ -f "$FAKE/$current.state" ] || { echo "ERROR: (ResourceNotFound)" >&2; exit 3; }
    if [[ "$*" == *ipAddress.fqdn* ]]; then echo "fitlife.example"; else cat "$FAKE/$current.state"; fi ;;
  "container start") echo "start $current" >> "$FAKE/calls" ;;
  "container delete") echo "delete $current" >> "$FAKE/calls" ;;
  "rest --method") id=$(sed -n 's#.*/subscriptions/\([^/]*\)/.*#\1#p' <<<"$*"); echo "rest $id" >> "$FAKE/rest"
                   [ ! -f "$FAKE/$id.costfail" ] || { echo "ERROR: (429) Too many requests" >&2; exit 1; }
                   [ "$(grep -c . "$FAKE/rest")" -gt "$(cat "$FAKE/$id.throttled" 2>/dev/null || echo 0)" ] || { echo "ERROR: (429)" >&2; exit 1; }
                   cat "$FAKE/$id.spent" ;;
  *) echo "unexpected az $*" >&2; exit 9 ;;
esac
STUB
cat > "$work/bin/curl" <<'STUB'
#!/usr/bin/env bash
if [[ "$*" == */health* ]]; then [ ! -f "$FAKE/$(cat "$FAKE/current").unhealthy" ]; exit; fi
echo '{"value":"github-token"}'
STUB
chmod +x "$work/bin/az" "$work/bin/curl"

a=00000000-0000-0000-0000-00000000000a
b=00000000-0000-0000-0000-00000000000b
c=00000000-0000-0000-0000-00000000000c
ca=11111111-0000-0000-0000-00000000000a
cb=22222222-0000-0000-0000-00000000000b
cc=33333333-0000-0000-0000-00000000000c

# setup <case>: a fresh stub directory in $FAKE. run <AZURE_SUBSCRIPTION_IDS> <accounts> [VAR=value...]: output in $out,
# exit code in $status
setup() { FAKE="$work/$1"; mkdir -p "$FAKE"; }
run() {
  out=$(env FAKE="$FAKE" FAKE_ACCOUNTS="$2" PATH="$work/bin:$PATH" AZURE_CLIENT_IDS="$a=$ca,$b=$cb,$c=$cc" \
    AZURE_COST_RETRY_SECONDS=0 AZURE_TENANT_ID=tenant ACTIONS_ID_TOKEN_REQUEST_URL="https://token.example/?x=1" ACTIONS_ID_TOKEN_REQUEST_TOKEN=t \
    GITHUB_OUTPUT="$FAKE/output" "${@:3}" "$script" "$1" rg-fitlife 2>&1)
  status=$?
}
test_report_captured() { echo "$out" | sed 's/^/      out: /'; sed 's/^/      calls: /' "$FAKE/calls" 2>/dev/null; }
called() { grep -qx "$1" "$FAKE/calls" 2>/dev/null; }
no_calls() { [ ! -s "$FAKE/calls" ]; }
deploys() { grep -qx "deploy=true" "$FAKE/output" 2>/dev/null; }
says() { grep -qF -- "$1" <<<"$out"; }
ok() { [ "$status" -eq 0 ]; }

setup healthy; echo Running > "$FAKE/$a.state"
run "$a,$b" "$a\tEnabled\n$b\tEnabled\n"
expect "a Running, healthy group in the active subscription is left alone" bash -c '[ "$1" -eq 0 ] && [ ! -s "$2/calls" ] && [ ! -s "$2/output" ]' _ "$status" "$FAKE"

setup unhealthy; echo Running > "$FAKE/$a.state"; touch "$FAKE/$a.unhealthy"
run "$a" "$a\tEnabled\n"
expect "a Running group whose /health doesn't answer fails the run" bash -c '[ "$1" -ne 0 ]' _ "$status"

setup stopped; echo Stopped > "$FAKE/$a.state"
run "$a" "$a\tEnabled\n"
expect "a Stopped group in the active subscription is started" called "start $a"
expect "starting it passes" ok

setup missing
run "$a" "$a\tEnabled\n"
expect "a missing group in the active subscription asks for a deploy" deploys
expect "asking for a deploy passes" ok

setup busy; echo Pending > "$FAKE/$a.state"
run "$a" "$a\tEnabled\n"
expect "a group being created is left alone" no_calls
expect "and is not deployed again" bash -c '! grep -q deploy "$1/output" 2>/dev/null' _ "$FAKE"

# The switch: the first subscription's credit ran out (Disabled), so the next Enabled one is active
setup switch; echo Running > "$FAKE/$a.state"
run "$a,$b" "$a\tDisabled\n$b\tEnabled\n"
expect "with the first subscription Disabled the next Enabled one gets the deploy" deploys
expect "the Disabled subscription is named and skipped" says "azure-keepalive $a::skip: the subscription is Disabled"

# Only one group costs and holds the DNS label: the group in any other subscription is deleted, also a stopped one
setup others; echo Running > "$FAKE/$a.state"; echo Stopped > "$FAKE/$b.state"; echo Running > "$FAKE/$c.state"
run "$a,$b,$c" "$a\tEnabled\n$b\tEnabled\n$c\tWarned\n"
expect "a stopped group in a later Enabled subscription is deleted" called "delete $b"
expect "a Running group in a later Warned subscription is deleted" called "delete $c"
expect "the active subscription's group is not deleted" bash -c '! grep -qx "delete $1" "$2/calls"' _ "$a" "$FAKE"

# The credit: within the margin of the amount the subscription is used up, so FitLife moves while it is still Enabled
setup credit; echo Running > "$FAKE/$a.state"; echo 650.5 > "$FAKE/$a.spent"
run "$a,$b" "$a\tEnabled\n$b\tEnabled\n" AZURE_CREDITS="$a=681@2026-12-10"
expect "a subscription within 150 of its credit has its group deleted" called "delete $a"
expect "the next subscription gets the deploy" deploys
expect "the deploy is told which subscription" grep -qx "subscription=$b" "$FAKE/output"
setup credit-left; echo Running > "$FAKE/$a.state"; echo 120 > "$FAKE/$a.spent"
run "$a,$b" "$a\tEnabled\n$b\tEnabled\n" AZURE_CREDITS="$a=681@2026-12-10"
expect "a subscription with credit left stays active" bash -c '[ "$1" -eq 0 ] && [ ! -s "$2/calls" ]' _ "$status" "$FAKE"
expect "and the log says how much is spent" says "azure-keepalive $a::credit: spent 120 of 681 since 2026-12-10"
setup credit-unread; echo Running > "$FAKE/$a.state"; touch "$FAKE/$a.costfail"
run "$a,$b" "$a\tEnabled\n$b\tEnabled\n" AZURE_CREDITS="$a=681@2026-12-10"
expect "a cost query that fails never switches" bash -c '[ "$1" -eq 0 ] && [ ! -s "$2/calls" ]' _ "$status" "$FAKE"
expect "and says so" says "azure-keepalive $a::the spend can't be read"
expect "after 4 tries" bash -c '[ "$(grep -c . "$1/rest")" -eq 4 ]' _ "$FAKE"
setup credit-throttled; echo Running > "$FAKE/$a.state"; echo 650 > "$FAKE/$a.spent"; echo 2 > "$FAKE/$a.throttled"
run "$a,$b" "$a\tEnabled\n$b\tEnabled\n" AZURE_CREDITS="$a=681@2026-12-10"
expect "a throttled cost query is tried again, and the switch still happens" called "delete $a"
setup credit-unlisted; echo Running > "$FAKE/$a.state"
run "$a,$b" "$a\tEnabled\n$b\tEnabled\n" AZURE_CREDITS="$b=681@2026-12-10"
expect "a subscription not in AZURE_CREDITS runs until it is Disabled" bash -c '[ "$1" -eq 0 ] && [ ! -s "$2/calls" ]' _ "$status" "$FAKE"

# Each subscription logs in with its own identity, so one that is gone can't block the others (#1387)
setup own; echo Running > "$FAKE/$a.state"
run "$a,$b" "$a\tEnabled\n$b\tEnabled\n"
expect "each subscription is logged in to with its own identity" bash -c '[ "$(tr "\n" " " < "$1/logins")" = "$2 $3 " ]' _ "$FAKE" "$ca" "$cb"
setup nologin
run "$a,$b" "$a\tEnabled\n$b\tEnabled\n" FAKE_LOGIN_FAILS="$ca"
expect "a subscription whose identity can't log in is skipped for the next" deploys
setup unmapped
run "$a,$b" "$a\tEnabled\n$b\tEnabled\n" AZURE_CLIENT_IDS="$b=$cb"
expect "a subscription with no identity in AZURE_CLIENT_IDS is skipped for the next" deploys

setup none
run "$a" "$a\tDisabled\n"
expect "no Enabled subscription fails the run" bash -c '[ "$1" -ne 0 ] && grep -qF "No Enabled subscription" <<<"$2"' _ "$status" "$out"
setup empty
run "" ""
expect "an empty AZURE_SUBSCRIPTION_IDS fails" bash -c '[ "$1" -ne 0 ]' _ "$status"

exit $(( failures > 0 ))
