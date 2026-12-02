#!/usr/bin/env bash
# Tests tools/ci/azure-stop-plan.sh (issue #651): when a deploy stops the container group, and when the 12-hour
# sweep stops it. The workflows that call it never run on a PR, so this test is the proof of the decision.
# Usage: tools/ci/azure-stop-plan.test.sh   (from the repo root, or anywhere in the repo; exit 0 = all pass)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

cd "$(git -C "$(dirname "$0")" rev-parse --show-toplevel)" || exit 2
script=tools/ci/azure-stop-plan.sh
failures=0

# expect_plan <label> <expected output> <expected exit code> <args...>
expect_plan() {
  local label=$1 want_out=$2 want_status=$3 out status
  shift 3
  out=$(bash "$script" "$@" 2>&1)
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

[ -f "$script" ] || { echo "FAIL  $script is missing"; exit 1; }

now=1764500000 # any fixed moment, in seconds since the epoch

# wait <deploy started> <now>: the seconds the deploy's stop step sleeps, so the group stops 30 minutes after the start
expect_plan "a deploy that started just now waits the full 30 minutes" 1800 0 wait "$now" "$now"
expect_plan "a deploy that started 10 minutes ago waits 20 more" 1200 0 wait "$((now - 600))" "$now"
expect_plan "a deploy that started exactly 30 minutes ago stops at once" 0 0 wait "$((now - 1800))" "$now"
expect_plan "a deploy that ran longer than 30 minutes stops at once, never a negative wait" 0 0 wait "$((now - 2400))" "$now"

# sweep <container state> <last deploy finished, or empty> <now>: stop, or skip with the reason
expect_plan "a running group with no deploy in the last 30 minutes is stopped" \
  "stop: the container group is Running and the last deploy finished 120 minutes ago" 0 \
  sweep Running "$((now - 7200))" "$now"
expect_plan "a running group with no deploy on record is stopped" \
  "stop: the container group is Running and no deploy is on record" 0 \
  sweep Running "" "$now"
expect_plan "a deploy that finished 10 minutes ago is left to its own stop step" \
  "skip: the last deploy finished 10 minutes ago, and its own stop step stops the group 30 minutes after it started" 0 \
  sweep Running "$((now - 600))" "$now"
expect_plan "a deploy that finished exactly 30 minutes ago no longer holds the sweep back" \
  "stop: the container group is Running and the last deploy finished 30 minutes ago" 0 \
  sweep Running "$((now - 1800))" "$now"
expect_plan "a stopped group is left alone" \
  "skip: the container group is Stopped, not Running" 0 \
  sweep Stopped "$((now - 7200))" "$now"
expect_plan "a group that doesn't exist is left alone" \
  "skip: the container group is Missing, not Running" 0 \
  sweep Missing "" "$now"

# Anything else is a mistake in the caller, never a silent skip or stop
expect_plan "an unknown command is refused" "usage: azure-stop-plan.sh wait <deploy started> <now> | sweep <state> <last deploy finished or empty> <now>" 2 start
expect_plan "a time that isn't a number of seconds is refused" "azure-stop-plan.sh: not a number of seconds: 2026-11-30T10:00:00Z" 2 \
  wait 2026-11-30T10:00:00Z "$now"
expect_plan "a sweep without a state is refused" "azure-stop-plan.sh: no container state" 2 sweep "" "" "$now"

exit $((failures > 0))
