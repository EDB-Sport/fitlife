#!/usr/bin/env bash
# Tests tools/ci/azure-keepalive.sh: the group is kept up in the first Enabled subscription of AZURE_SUBSCRIPTION_IDS,
# and stopped in every later one. Each case runs the script with stub `az` and `curl`, so no Azure is needed. The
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
# $FAKE/calls as "start <id>" and "stop <id>". Stub curl: GitHub's token answer, and /health fails when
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
  "container stop") echo "stop $current" >> "$FAKE/calls" ;;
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
    AZURE_TENANT_ID=tenant ACTIONS_ID_TOKEN_REQUEST_URL="https://token.example/?x=1" ACTIONS_ID_TOKEN_REQUEST_TOKEN=t \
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

# Only one group costs: a Running group in a later subscription is stopped, also in a Warned one
setup others; echo Running > "$FAKE/$a.state"; echo Running > "$FAKE/$b.state"; echo Running > "$FAKE/$c.state"
run "$a,$b,$c" "$a\tEnabled\n$b\tEnabled\n$c\tWarned\n"
expect "a Running group in a later Enabled subscription is stopped" called "stop $b"
expect "a Running group in a later Warned subscription is stopped" called "stop $c"
expect "the active subscription's group is not stopped" bash -c '! grep -qx "stop $1" "$2/calls"' _ "$a" "$FAKE"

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
