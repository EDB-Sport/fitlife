#!/usr/bin/env bash
# Tests for tools/ci/test-report.sh (issue #375): a tools/ci/*.test.sh run prints only its FAIL lines
# and one summary line "N cases, M failed"; VERBOSE=1 prints the PASS lines again. Exit codes stay the same.
# Usage: tools/ci/test-report.test.sh   (VERBOSE=1 for the PASS lines; exit code 0 = every case passes)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

here=$(cd "$(dirname "$0")" && pwd)
failures=0
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT

# fake <name> <body>: a *.test.sh in $tmp that sources the real helper, then runs <body>.
fake() {
  printf '#!/usr/bin/env bash\n. "%s/test-report.sh"\n%s\n' "$here" "$2" >"$tmp/$1"
  chmod +x "$tmp/$1"
}

# run [VAR=value...] <name>: runs a fake as the ci-scripts job does, outside any other test. Sets out and status.
run() {
  out=$(env -u TEST_REPORT_RAW -u VERBOSE "$@" 2>&1)
  status=$?
}

check() { # check <description> <command...>
  if "${@:2}"; then
    echo "PASS  $1"
  else
    echo "FAIL  $1"
    sed 's/^/      got: /' <<<"$out"
    failures=$((failures + 1))
  fi
}

has() { grep -qxF -- "$1" <<<"$out"; }
lacks() { ! grep -qF -- "$1" <<<"$out"; }

fake green.test.sh 'echo "PASS  one"; echo; echo "PASS  two"'
fake note.test.sh 'echo "PASS  one"; echo "needs yq"; exit 2'
fake red.test.sh 'echo "PASS  one"; echo "FAIL  two: expected exit 0, got exit 1"; echo "  detail of two"; echo "PASS  three"; exit 1'
fake code.test.sh 'echo "FAIL  one"; exit 3'
fake crash.test.sh 'echo "PASS  one"; exit 2'
fake nested.test.sh "out=\$('$tmp/green.test.sh'); echo \"\$out\" | sed 's/^/inner: /'"

run "$tmp/green.test.sh"
check "a green run prints only the summary" test "$out" = "2 cases, 0 failed"
check "a green run exits 0" test "$status" = 0

run "$tmp/red.test.sh"
check "a red run hides the PASS lines" lacks "PASS"
check "a red run prints the FAIL line with its expected and actual" has "FAIL  two: expected exit 0, got exit 1"
check "a red run prints the detail lines under a FAIL line" has "  detail of two"
check "a red run ends with one summary line" test "$(tail -1 <<<"$out")" = "3 cases, 1 failed"
check "a red run exits non-zero" test "$status" = 1

run VERBOSE=1 "$tmp/red.test.sh"
check "VERBOSE=1 prints the PASS lines" has "PASS  one"
check "VERBOSE=1 prints the FAIL lines" has "FAIL  two: expected exit 0, got exit 1"
check "VERBOSE=1 ends with the same summary line" test "$(tail -1 <<<"$out")" = "3 cases, 1 failed"

run "$tmp/note.test.sh"
check "a line that is neither PASS nor FAIL is printed, so an error stays visible" has "needs yq"

run "$tmp/code.test.sh"
check "the script's own exit code is kept" test "$status" = 3

run "$tmp/crash.test.sh"
check "a script that stops non-zero without a FAIL line says so" has "FAIL  crash.test.sh stopped with exit 2 before any case failed"
check "a script that stops non-zero counts as one failed case" test "$(tail -1 <<<"$out")" = "2 cases, 1 failed"
check "a script that stops non-zero keeps its exit code" test "$status" = 2

run "$tmp/nested.test.sh"
check "a *.test.sh run by another test prints raw lines, for that test to check" has "inner: PASS  one"
check "a *.test.sh run by another test has no summary line of its own" lacks "inner: 2 cases"

# A FAIL line shows what the case got (issue #477): test_report_got prints the command a failed case ran, with its
# arguments expanded, and test_report_tail the last lines of what it captured.
fake got.test.sh 'out=$(printf "line %s\\n" $(seq 1 25)); if test "$out" = want; then echo "PASS  x"; else echo "FAIL  x"; test_report_got test "the value" = want; test_report_tail out "$out"; exit 1; fi'
run "$tmp/got.test.sh"
check "test_report_got prints the failed command with its arguments expanded" has "      ran: test the\\ value = want"
check "test_report_tail prints the last line the case captured" has "      out: line 25"
check "test_report_tail prints the last 20 lines only" lacks "out: line 5"
check "a case with test_report_got still counts as one failed case" test "$(tail -1 <<<"$out")" = "1 cases, 1 failed"

# The case helpers (#1077): pass, fail and expect print the one PASS/FAIL line every *.test.sh shares, and a
# failed expect shows the command it ran, so a red run names what was checked.
fake helpers.test.sh 'failures=0
expect "a command that exits 0" true
expect "a command with arguments passes" test 1 = 1
expect "a command that fails" false
pass "a passing case"
fail "a failing case"
exit $((failures > 0))'
run VERBOSE=1 "$tmp/helpers.test.sh"
check "expect passes a command that exits 0" has "PASS  a command that exits 0"
check "expect passes a command with arguments" has "PASS  a command with arguments passes"
check "expect fails a command that exits non-zero" has "FAIL  a command that fails"
check "expect shows the command a failed case ran" has "      ran: false"
check "pass prints a PASS line" has "PASS  a passing case"
check "fail prints a FAIL line" has "FAIL  a failing case"
check "the summary counts every pass, fail and expect case" test "$(tail -1 <<<"$out")" = "5 cases, 2 failed"
check "the failed expect and fail cases make the run exit non-zero" test "$status" != 0

# A script whose cases capture output shows it under the FAIL line (#1079 review): it defines test_report_captured,
# which expect calls after the command it ran, so a red run needs no re-run to see what the script printed.
fake captured.test.sh 'failures=0
out=$(printf "line %s\\n" $(seq 1 25)); err=oops
test_report_captured() { test_report_tail out "$out"; test_report_tail err "$err"; }
expect "a case that fails with captured output" false
exit $((failures > 0))'
run "$tmp/captured.test.sh"
check "expect calls the script's test_report_captured hook" has "      out: line 25"
check "test_report_captured shows the other captured text too" has "      err: oops"
check "the command the failed case ran is still named" has "      ran: false"
check "the captured output does not change the failed-case count" test "$(tail -1 <<<"$out")" = "1 cases, 1 failed"

# planted <script> <helper>: a copy of a tools/ci/*.test.sh with one case that fails on purpose. Its FAIL line has to
# show what the case got, so a red run needs no re-run to see the cause (#477). The case goes above the last line, the exit.
planted() {
  sed -e "s|\$(dirname \"\${BASH_SOURCE\[0\]}\")|$here|; s|\$(dirname \"\$0\")|$here|" \
    -e "\$i\\
$2 \"planted case\" test planted-value = want" "$here/$1" >"$tmp/$1"
  run bash "$tmp/$1"
}
for planted_case in summarize.test.sh:check ci-workflow.test.sh:expect image-scan.test.sh:check; do
  planted "${planted_case%%:*}" "${planted_case##*:}"
  check "${planted_case%%:*}: a failed case shows the command it ran" has "      ran: test planted-value = want"
  check "${planted_case%%:*}: a failed case still fails the run" test "$status" != 0
done

# security-steps.test.sh:expect_trigger (PR #559 review): the trigger cases run before the tool check, so the planted
# case goes there and the copy stops after it, without needing yq or docker.
sed -e "s|\$(dirname \"\${BASH_SOURCE\[0\]}\")|$here|; s|\$(dirname \"\$0\")|$here|" \
  -e '/^for tool in yq docker git/i\
expect_trigger "planted case" test planted-value = want\
[ "$failures" -eq 0 ]; exit' "$here/security-steps.test.sh" >"$tmp/security-steps.test.sh"
run bash "$tmp/security-steps.test.sh"
check "security-steps.test.sh: a failed trigger case shows the command it ran" has "      ran: test planted-value = want"
check "security-steps.test.sh: a failed trigger case still fails the run" test "$status" != 0

# The change is one shared helper: every tools/ci/*.test.sh sources it before it prints anything.
for test in "$here"/*.test.sh; do
  out="no such line in lines 2-12 of $test"
  check "$(basename "$test") sources test-report.sh" \
    grep -qxF '. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"' <(sed -n '2,12p' "$test")
done

# defines_case_helper <file>: the guard that keeps a tools/dev/*.test.sh from defining a case helper of its own
# (#1079). It catches every bash definition form — "name() {", "name () {", "function name {" — an indented line,
# and a helper whose name only starts with one of the shared names.
defines_case_helper() {
  grep -qE '^[[:space:]]*(function[[:space:]]+)?(expect|pass|fail|check)[a-z_]*[[:space:]]*(\(\))?[[:space:]]*\{' "$1"
}
defines_no_case_helper() { ! defines_case_helper "$1"; }

# Every tools/dev/*.test.sh uses the same helper too (#1079): its case helpers, and the report unless the script
# keeps its own PASS lines and summary with TEST_REPORT_RAW.
for test in "$here"/../dev/*.test.sh; do
  name=$(basename "$test")
  out="no such line in lines 2-12 of $test"
  check "$name sources ../ci/test-report.sh" \
    grep -qxF '. "$(dirname "${BASH_SOURCE[0]}")/../ci/test-report.sh"' <(sed -n '2,12p' "$test")
  out="$test still defines a case helper of its own"
  check "$name defines no case helper of its own" defines_no_case_helper "$test"
done

# The guard catches the forms the first version missed (#1079 review), and a call to the shared helper is not one.
printf 'expect() { :; }\n' >"$tmp/guard-expect.test.sh"
check "the local-helper guard catches 'expect()'" defines_case_helper "$tmp/guard-expect.test.sh"
printf 'function expect { :; }\n' >"$tmp/guard-function.test.sh"
check "the local-helper guard catches 'function expect'" defines_case_helper "$tmp/guard-function.test.sh"
printf 'expect () { :; }\n' >"$tmp/guard-space.test.sh"
check "the local-helper guard catches 'expect ()'" defines_case_helper "$tmp/guard-space.test.sh"
printf '  check_run() { :; }\n' >"$tmp/guard-indented.test.sh"
check "the local-helper guard catches an indented definition" defines_case_helper "$tmp/guard-indented.test.sh"
printf 'expect "a case" true\n' >"$tmp/guard-call.test.sh"
check "the local-helper guard allows a case that uses expect" defines_no_case_helper "$tmp/guard-call.test.sh"

# A red case shows what it captured (#1079 review): the nine scripts whose old local helpers dumped the stub's output
# and the calls it made under the FAIL line define test_report_captured, because the shared helpers cannot know the
# script's variables. expect calls it after the command the case ran.
for name in board browser-tests check docker-clean feature-status pr-body pr-gates preview wait-ci; do
  out="no test_report_captured hook in ${name}.test.sh"
  check "${name}.test.sh defines the red-case hook" \
    grep -qE '^test_report_captured\(\)' "$here/../dev/${name}.test.sh"
done

# End to end (#1079 review): board.sh and board.test.sh copied into a temp repo, with board.sh's unknown-column exit
# changed from 2 to 3. The failing case must show the stderr board.sh printed, not only the test it ran.
board="$tmp/board"
mkdir -p "$board/tools/dev" "$board/tools/ci"
cp "$here/../dev/board.sh" "$here/../dev/board.test.sh" "$board/tools/dev/"
cp "$here/test-report.sh" "$board/tools/ci/"
git -C "$board" init --quiet
sed '/unknown status/ s/exit 2/exit 3/' "$board/tools/dev/board.sh" >"$board/tools/dev/board.sh.new"
chmod +x "$board/tools/dev/board.sh.new"
mv "$board/tools/dev/board.sh.new" "$board/tools/dev/board.sh"
run bash "$board/tools/dev/board.test.sh"
check "a real red case shows the stderr it captured" has "      stderr: unknown status: Doing (To Do, In Progress, Review)"
check "a real red case still names the check that failed" has "FAIL  an unknown column: usage line on stderr, exit 2, no change"
check "a real red case keeps the script's exit code" test "$status" = 1

# A real script on a green run (PR #476 review): security-steps.test.sh printed the gitleaks step's output
# and its shell on every run. It needs yq and docker, which the ci-scripts job has.
if command -v yq >/dev/null && timeout 30 docker info >/dev/null 2>&1; then
  run "$here/security-steps.test.sh"
  check "security-steps.test.sh on a green run prints only the summary" \
    bash -c '[[ $1 =~ ^[0-9]+\ cases,\ 0\ failed$ ]]' _ "$out"
else
  echo "skipped: security-steps.test.sh on a green run (needs yq and docker)"
fi

exit $((failures > 0))
