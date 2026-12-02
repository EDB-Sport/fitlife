#!/usr/bin/env bash
# Shared report for every tools/ci/*.test.sh (issue #375). Source it first, before the script prints anything:
#   . "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
# It runs the script again with its stdout through a filter, so a run prints only what is wrong:
#   - "PASS  …" lines and blank lines are hidden; VERBOSE=1 prints them again.
#   - "FAIL  …" lines and the lines under them (expected, actual, captured output) are printed.
#   - One summary line ends the run: "N cases, M failed".
# The exit code is the script's own. A script that stops non-zero without a FAIL line gets one, naming the exit code.
# A *.test.sh that another test runs (TEST_REPORT_RAW is set) prints its raw lines, for that test to check.
# Under a FAIL line a case shows what it got (issue #477), with two helpers:
#   test_report_got <command...>       the command the case ran, its arguments expanded (cut at 500 characters)
#   test_report_tail <label> <text>    the last 20 lines of what the case captured, each line starting with "<label>: "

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
  local line="$(basename "$0") needs python3, which does not run here: install it (on Windows from python.org, or winget install Python.Python.3.13), or turn off the Microsoft Store alias (Settings > Apps > Advanced app settings > App execution aliases)"
  if [ "${CI:-}" = true ]; then
    echo "FAIL  $line"
    exit 1
  fi
  echo "SKIP: $line"
  exit 0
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
