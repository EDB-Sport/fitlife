#!/usr/bin/env bash
# Shared report for the *.test.sh under tools/ (tools/ci since #375; tools/dev since #1079). Source it first, before
# the script prints anything:
#   . "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"          (tools/ci)
#   . "$(dirname "${BASH_SOURCE[0]}")/../ci/test-report.sh"   (tools/dev)
# A script that keeps its own PASS lines and summary sets TEST_REPORT_RAW=1 before sourcing; the case helpers then
# still print and count every case, and the script keeps its own summary and exit code (#1079).
# It runs the script again with its stdout through a filter, so a run prints only what is wrong:
#   - "PASS  …" lines and blank lines are hidden; VERBOSE=1 prints them again.
#   - "FAIL  …" lines and the lines under them (expected, actual, captured output) are printed.
#   - One summary line ends the run: "N cases, M failed".
# The exit code is the script's own. A script that stops non-zero without a FAIL line gets one, naming the exit code.
# A *.test.sh that another test runs (TEST_REPORT_RAW is set) prints its raw lines, for that test to check.
# Under a FAIL line a case shows what it got (issue #477), with two helpers:
#   test_report_got <command...>       the command the case ran, its arguments expanded (cut at 500 characters)
#   test_report_tail <label> <text>    the last 20 lines of what the case captured, each line starting with "<label>: "
# It also holds the case helpers every *.test.sh shares (issue #1077), so a case prints the same in every script:
#   pass <description>                 a passing case: "PASS  <description>"
#   fail <description>                 a failing case: "FAIL  <description>", counted for the summary
#   expect <description> <command...>  runs the command: pass when it exits 0, else fail, with the command it ran
#                                      (test_report_got), so a red run names what was checked
# A script whose cases capture output (a stub's stdout, the calls it made) defines test_report_captured; expect calls
# it after the command it ran, so what the case captured shows under the FAIL line too (#1079 review).
# A script sets its own `failures=0` before its first case; the report's summary counts every PASS/FAIL line.

test_report_got() {
  local ran
  ran=$(printf ' %q' "$@")
  echo "      ran:${ran:0:500}"
}

test_report_tail() {
  [ -n "$2" ] || return 0
  tail -n 20 <<<"$2" | sed "s/^/      $1: /"
}

# test_report_needs_python3: the first line of a test whose cases run python3 (#950). When python3 doesn't run, as with
# the Microsoft Store alias on Windows (it exits 49), the test says so in one line and stops: it skips on a laptop and
# fails in CI (CI=true, set by GitHub Actions), as the PyYAML guard does (#449). Tests: tools/ci/python3-guard.test.sh
test_report_needs_python3() {
  [ "$(python3 -c 'print(1)' 2>/dev/null)" = 1 ] && return 0
  local line
  line="$(basename "$0") needs python3, which does not run here: install it (on Windows from python.org, or winget install Python.Python.3.13), or turn off the Microsoft Store alias (Settings > Apps > Advanced app settings > App execution aliases)"
  if [ "${CI:-}" = true ]; then
    echo "FAIL  $line"
    exit 1
  fi
  echo "SKIP: $line"
  exit 0
}

pass() { echo "PASS  $1"; }

fail() {
  echo "FAIL  $1"
  failures=$((failures + 1))
}

expect() {
  local description=$1
  shift
  if "$@"; then
    pass "$description"
  else
    fail "$description"
    test_report_got "$@"
    # The script's own captured output, when it defines the hook: the shared helper cannot know its variables.
    if declare -F test_report_captured >/dev/null; then test_report_captured; fi
  fi
}

if [ -z "${TEST_REPORT_RAW:-}" ]; then
  export TEST_REPORT_RAW=1
  test_report_counts=$(mktemp)
  "$BASH" "$0" "$@" | awk -v verbose="${VERBOSE:-0}" -v counts="$test_report_counts" '
    /^PASS / { cases++; if (verbose == "1") print; fflush(); next }
    /^FAIL / { cases++; failed++; print; fflush(); next }
    /^[[:space:]]*$/ { if (verbose == "1") print; next }
    { print; fflush() }
    END { print cases + 0, failed + 0 > counts }
  '
  test_report_status=${PIPESTATUS[0]}
  read -r test_report_cases test_report_failed <"$test_report_counts"
  rm -f "$test_report_counts"
  if [ "$test_report_status" != 0 ] && [ "$test_report_failed" = 0 ]; then
    echo "FAIL  $(basename "$0") stopped with exit $test_report_status before any case failed"
    test_report_cases=$((test_report_cases + 1)) test_report_failed=1
  fi
  echo "$test_report_cases cases, $test_report_failed failed"
  exit "$test_report_status"
fi
