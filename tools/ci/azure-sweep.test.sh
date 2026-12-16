#!/usr/bin/env bash
# Tests tools/ci/azure-sweep.sh (issues #651, #918, #1387): the sweep checks the container group in every Enabled subscription
# of AZURE_SUBSCRIPTION_IDS, logged in with that subscription's own sweep identity, with tools/ci/azure-stop-plan.sh's
# decision for each. Each case runs the script with stub `az`, `curl` and `date`, so no Azure is needed. The
# workflow never runs on a PR, so this test is the proof of the loop.
# Usage: tools/ci/azure-sweep.test.sh   (from the repo root, or anywhere in the repo; exit 0 = all pass)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

here=$(cd "$(dirname "$0")" && pwd)
script="$here/azure-sweep.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
failures=0

[ -f "$script" ] || { echo "FAIL  $script is missing"; exit 1; }

# Stub curl: GitHub's token answer. Stub az: `az login … --username <client> …` is logged to $FAKE/logins and fails for a
# client id in $FAKE_LOGIN_FAILS. `az account list` prints $FAKE_ACCOUNTS (id<TAB>state lines). `az account set` makes a subscription the
# current one, and every other answer is that subscription's: $FAKE/<id>.state is the group's state (no file: the group
# is missing, so `az container show` fails), $FAKE/<id>.finished the last deploy's timestamp, $FAKE/<id>.broken makes
# its deployment list fail, $FAKE/<id>.denied makes `az container show` fail with an authorization error (#947). Every call is logged to $FAKE/calls; a stop as "stop <id> <resource group> <group>".
mkdir -p "$work/bin"
cat > "$work/bin/az" <<'EOF'
#!/usr/bin/env bash
echo "az $*" >> "$FAKE/calls"
current=$(cat "$FAKE/current" 2>/dev/null)
case "$1 $2" in
  "login --service-principal")
    client=$(sed -n 's/.*--username \([^ ]*\).*/\1/p' <<<"$*"); echo "$client" >> "$FAKE/logins"
    [[ " ${FAKE_LOGIN_FAILS:-} " != *" $client "* ]] || { echo "ERROR: AADSTS700016: $client not found" >&2; exit 1; } ;;
  "account list") printf '%b' "$FAKE_ACCOUNTS" ;;
  "account set") echo "$4" > "$FAKE/current" ;;
  "container show") [ ! -f "$FAKE/$current.denied" ] || { echo "ERROR: (AuthorizationFailed) The client does not have authorization" >&2; exit 1; }
                    [ -f "$FAKE/$current.state" ] || { echo "ERROR: (ResourceNotFound)" >&2; exit 3; }; cat "$FAKE/$current.state" ;;
  "deployment group") [ ! -f "$FAKE/$current.broken" ] || { echo "ERROR: (AuthorizationFailed)" >&2; exit 1; }
                      cat "$FAKE/$current.finished" 2>/dev/null; exit 0 ;;
  "container stop") echo "stop $current $4 $6" >> "$FAKE/calls" ;;
  *) echo "unexpected az $*" >&2; exit 9 ;;
esac
EOF
# Stub date: now is $FAKE_NOW; `date -d @<seconds> +%s` gives the seconds back (the stub az's timestamps are @<seconds>).
cat > "$work/bin/date" <<'EOF'
#!/usr/bin/env bash
case "$1" in
  -d) echo "${2#@}" ;;
  +%s) echo "$FAKE_NOW" ;;
  *) echo "2026-12-01T12:17:00Z" ;;
esac
EOF
cat > "$work/bin/curl" <<'EOF'
#!/usr/bin/env bash
echo '{"value":"github-token"}'
EOF
chmod +x "$work/bin/az" "$work/bin/date" "$work/bin/curl"

now=1764591420
a=00000000-0000-0000-0000-00000000000a
b=00000000-0000-0000-0000-00000000000b
c=00000000-0000-0000-0000-00000000000c
ca=11111111-0000-0000-0000-00000000000a
cb=22222222-0000-0000-0000-00000000000b
cc=33333333-0000-0000-0000-00000000000c

# run <case name> <AZURE_SUBSCRIPTION_IDS> <accounts> [VAR=value...]: output in $out, exit code in $status, stub files in $FAKE
run() {
  FAKE="$work/$1"
  mkdir -p "$FAKE"
  rm -f "$FAKE/logins"
  out=$(env FAKE="$FAKE" FAKE_ACCOUNTS="$3" FAKE_NOW="$now" PATH="$work/bin:$PATH" AZURE_CLIENT_IDS="$a=$ca,$b=$cb,$c=$cc" \
    AZURE_TENANT_ID=tenant ACTIONS_ID_TOKEN_REQUEST_URL="https://token.example/?x=1" ACTIONS_ID_TOKEN_REQUEST_TOKEN=t \
    "${@:4}" "$script" "$2" rg-fitlife 2>&1)
  status=$?
}
# expect_sweep <label> <command...>: a case, with the run's output and the stub's calls under a failure
expect_sweep() {
  if "${@:2}"; then pass "$1"; else
    fail "$1"; echo "$out" | sed 's/^/      /'; sed 's/^/      calls: /' "$FAKE/calls" 2>/dev/null
  fi
}
says() { grep -qF -- "$1" <<<"$out"; }
stopped() { grep -qx "stop $1 rg-fitlife fitlife" "$FAKE/calls"; }
stops() { grep -c '^stop ' "$FAKE/calls"; }

# Two Enabled subscriptions, each with a group left running: both are stopped, each in its own subscription
run both "$a,$b" "$a\tEnabled\n$b\tEnabled\n"
echo Running > "$FAKE/$a.state"; echo Running > "$FAKE/$b.state"
run both "$a,$b" "$a\tEnabled\n$b\tEnabled\n"
expect_sweep "a group left running in each Enabled subscription is stopped in each" bash -c '[ "$1" -eq 0 ] && [ "$2" -eq 2 ]' _ "$status" "$(stops)"
expect_sweep "the stop in the first subscription is in that subscription" stopped "$a"
expect_sweep "the stop in the second subscription is in that subscription" stopped "$b"
expect_sweep "the log names each subscription with its decision" bash -c 'grep -q "azure-sweep $2::stop:" <<<"$1" && grep -q "azure-sweep $3::stop:" <<<"$1"' _ "$out" "$a" "$b"

# The decision is azure-stop-plan.sh's, per subscription: a deploy that finished 10 minutes ago is left to its own stop
run recent "$a,$b" "$a\tEnabled\n$b\tEnabled\n"
echo Running > "$FAKE/$a.state"; echo "@$((now - 600))" > "$FAKE/$a.finished"
echo Running > "$FAKE/$b.state"; echo "@$((now - 7200))" > "$FAKE/$b.finished"
run recent "$a,$b" "$a\tEnabled\n$b\tEnabled\n"
expect_sweep "a deploy that finished 10 minutes ago is skipped, an older one is stopped" bash -c '[ "$1" -eq 0 ] && [ "$2" -eq 1 ]' _ "$status" "$(stops)"
expect_sweep "the older deploy's group is the one stopped" stopped "$b"
expect_sweep "the log says why the recent one is skipped" says "azure-sweep $a::skip:"

# A missing group is nothing to stop
run missing "$a" "$a\tEnabled\n"
expect_sweep "a subscription without the group stops nothing" bash -c '[ "$1" -eq 0 ] && [ "$2" -eq 0 ]' _ "$status" "$(stops)"
expect_sweep "the log says the group is missing there" says "azure-sweep $a::skip: the container group is Missing"

# Disabled and invisible subscriptions are named and skipped; the Enabled one is still swept
run skipped "$a,$b,$c" "$a\tDisabled\n$c\tEnabled\n"
echo Running > "$FAKE/$c.state"
run skipped "$a,$b,$c" "$a\tDisabled\n$c\tEnabled\n"
expect_sweep "only the Enabled subscription is swept" bash -c '[ "$1" -eq 0 ] && [ "$2" -eq 1 ]' _ "$status" "$(stops)"
expect_sweep "the Enabled one is stopped" stopped "$c"
expect_sweep "a Disabled subscription is named and skipped" says "azure-sweep $a::skip: the subscription is Disabled"
expect_sweep "a subscription the identity can't see is named and skipped" says "azure-sweep $b::skip: the subscription is not visible to the sweep identity"
expect_sweep "no az call is made in a skipped subscription" bash -c '! grep -q -- "--subscription $1" "$2" && ! grep -q -- "--subscription $3" "$2"' _ "$a" "$FAKE/calls" "$b"

# A subscription that is no longer Enabled can still run resources: Warned and PastDue are swept too (review of #932)
run warned "$a,$b,$c" "$a\tWarned\n$b\tPastDue\n$c\tDeleted\n"
echo Running > "$FAKE/$a.state"; echo Running > "$FAKE/$b.state"
run warned "$a,$b,$c" "$a\tWarned\n$b\tPastDue\n$c\tDeleted\n"
expect_sweep "a group left running in a Warned subscription is stopped" stopped "$a"
expect_sweep "a group left running in a PastDue subscription is stopped" stopped "$b"
expect_sweep "a Deleted subscription is named and skipped" says "azure-sweep $c::skip: the subscription is Deleted"
expect_sweep "the Warned and PastDue run passes" bash -c '[ "$1" -eq 0 ]' _ "$status"

# A failure in one subscription doesn't stop the sweep of the next, and the run fails at the end
run broken "$a,$b" "$a\tEnabled\n$b\tEnabled\n"
echo Running > "$FAKE/$a.state"; touch "$FAKE/$a.broken"; echo Running > "$FAKE/$b.state"
run broken "$a,$b" "$a\tEnabled\n$b\tEnabled\n"
expect_sweep "a failure in one subscription fails the run" bash -c '[ "$1" -ne 0 ]' _ "$status"
expect_sweep "the next subscription is still swept" stopped "$b"
expect_sweep "the failure names its subscription" says "::error title=azure-sweep $a::"

# A group the identity may not read is not a missing group (#947): only "not found" reads as Missing
run denied "$a,$b" "$a\tEnabled\n$b\tEnabled\n"
echo Running > "$FAKE/$a.state"; touch "$FAKE/$a.denied"; echo Running > "$FAKE/$b.state"
run denied "$a,$b" "$a\tEnabled\n$b\tEnabled\n"
expect_sweep "a group the identity can't read fails the run" bash -c '[ "$1" -ne 0 ]' _ "$status"
expect_sweep "the failure names the subscription whose group it can't read" says "::error title=azure-sweep $a::"
expect_sweep "the group it can't read isn't taken as Missing" bash -c '! grep -qF "azure-sweep $1::skip: the container group is Missing" <<<"$2"' _ "$a" "$out"
expect_sweep "the next subscription is still swept after a group it can't read" stopped "$b"

# Each subscription is swept with its own sweep identity, so one that is gone can't block the others (#1387)
run own "$a,$b" "$a\tEnabled\n$b\tEnabled\n"
echo Running > "$FAKE/$a.state"; echo Running > "$FAKE/$b.state"
run own "$a,$b" "$a\tEnabled\n$b\tEnabled\n"
expect_sweep "each subscription is swept after a log-in with its own identity" \
  bash -c '[ "$(tr "\n" " " < "$1")" = "$2 $3 " ]' _ "$FAKE/logins" "$ca" "$cb"
run nologin "$a,$b" "$a\tEnabled\n$b\tEnabled\n"
echo Running > "$FAKE/$b.state"
run nologin "$a,$b" "$a\tEnabled\n$b\tEnabled\n" FAKE_LOGIN_FAILS="$ca"
expect_sweep "a subscription whose identity can't log in is named and skipped" says "azure-sweep $a::skip: the sweep identity can't log in"
expect_sweep "the next subscription is still swept after a failed log-in" stopped "$b"
expect_sweep "a failed log-in doesn't fail the run when another subscription was checked" bash -c '[ "$1" -eq 0 ]' _ "$status"
run unmapped "$a,$b" "$a\tEnabled\n$b\tEnabled\n"
echo Running > "$FAKE/$b.state"
run unmapped "$a,$b" "$a\tEnabled\n$b\tEnabled\n" AZURE_CLIENT_IDS="$b=$cb"
expect_sweep "a subscription with no sweep identity in AZURE_CLIENT_IDS is named and skipped" \
  says "azure-sweep $a::skip: no identity for this subscription in AZURE_CLIENT_IDS"
expect_sweep "the mapped subscription is still swept" stopped "$b"
run nonelogin "$a" "$a\tEnabled\n" FAKE_LOGIN_FAILS="$ca"
expect_sweep "no subscription checked because every log-in failed is an error" bash -c '[ "$1" -ne 0 ]' _ "$status"

# Nothing to sweep is an error, so a wrong variable or identity shows as a red run
run empty "" ""
expect_sweep "an empty AZURE_SUBSCRIPTION_IDS fails" bash -c '[ "$1" -ne 0 ] && grep -qF "AZURE_SUBSCRIPTION_IDS" <<<"$2"' _ "$status" "$out"
run none "$a" "$a\tDisabled\n"
expect_sweep "no Enabled subscription fails, so a red run shows it" bash -c '[ "$1" -ne 0 ] && grep -qF "no Enabled subscription" <<<"$2"' _ "$status" "$out"

exit $(( failures > 0 ))
