#!/usr/bin/env bash
# Tests tools/dev/check.sh with a stubbed dotnet (issues #603, #672): on green only each step's seconds, the total and
# "all checks green"; one FAIL block per failed check.
# Usage: tools/dev/check.test.sh   (from the repo root, or anywhere in the repo; exit 0 = pass)
# Never calls the real dotnet: DOTNET, CHECK_CONTRACTS and CHECK_SCRIPT_TESTS point at stubs, and CHECK_CLOCK at a fake clock.
# Every expect line checks the status of the test before it, so a $? after [ ] is meant here.
# The case helpers from tools/ci/test-report.sh; TEST_REPORT_RAW keeps this script's own PASS lines and summary (#1079).
# shellcheck disable=SC2319
export TEST_REPORT_RAW=1
. "$(dirname "${BASH_SOURCE[0]}")/../ci/test-report.sh"
set -uo pipefail

cd "$(git -C "$(dirname "$0")" rev-parse --show-toplevel)" || exit 2
script=tools/dev/check.sh
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
failures=0
mkdir "$tmp/d" # the stubs read their output and failure markers here; each case sets and clears its own
pinned=$(sed -n -E 's/.*"version"[[:space:]]*:[[:space:]]*"([^"]+)".*/\1/p' global.json | head -n 1)

# Stub dotnet: logs its arguments, prints "$STUB_DIR/<verb>.out" if there is one and fails if "$STUB_DIR/<verb>.fail" exists.
# Every stub also moves the fake clock on by the seconds in "$STUB_DIR/<verb or name>.secs" (no file: it stands still).
# --list-sdks (#1018) is not logged: it prints "$STUB_DIR/sdks.out" if there is one, else the SDK global.json pins.
cat >"$tmp/dotnet" <<'STUB'
#!/usr/bin/env bash
if [ "$1" = --list-sdks ]; then
  if [ -f "$STUB_DIR/sdks.out" ]; then cat "$STUB_DIR/sdks.out"; else echo "$STUB_PINNED [/stub/sdk]"; fi
  exit 0
fi
echo "dotnet $*" >>"$STUB_LOG"
"$STUB_TICK" "$1"
[ ! -f "$STUB_DIR/$1.out" ] || cat "$STUB_DIR/$1.out"
[ ! -f "$STUB_DIR/$1.fail" ]
STUB
# Stub for check-contracts.sh and for a script test: the same rules, keyed by the stub's own file name.
cat >"$tmp/stub" <<'STUB'
#!/usr/bin/env bash
name=$(basename "$0")
echo "$name $*" >>"$STUB_LOG"
"$STUB_TICK" "$name"
[ ! -f "$STUB_DIR/$name.out" ] || cat "$STUB_DIR/$name.out"
[ ! -f "$STUB_DIR/$name.fail" ]
STUB
cp "$tmp/stub" "$tmp/contracts"
cp "$tmp/stub" "$tmp/scripts.test.sh"
# The fake clock: CHECK_CLOCK prints the time in "$STUB_CLOCK", the stubs move it on, so a case sets how long a step takes and nothing waits.
cat >"$tmp/clock" <<'STUB'
#!/usr/bin/env bash
cat "$STUB_CLOCK"
STUB
cat >"$tmp/tick" <<'STUB'
#!/usr/bin/env bash
[ -f "$STUB_DIR/$1.secs" ] || exit 0
echo $(($(cat "$STUB_CLOCK") + $(cat "$STUB_DIR/$1.secs"))) >"$STUB_CLOCK"
STUB
chmod +x "$tmp/dotnet" "$tmp/stub" "$tmp/contracts" "$tmp/scripts.test.sh" "$tmp/clock" "$tmp/tick"

# run [changed file...] -- [check.sh args...]: runs the script against the stubs, sets $out, $err and $code.
# The changed files stand in for the git diff against origin/develop. $script_tests is the CHECK_SCRIPT_TESTS list (empty: unset,
# so check.sh finds the script tests of the repo it runs in). $changed_list is the CHECK_CHANGED_FILES file (default: the one run writes).
script_tests=$tmp/scripts.test.sh
changed_list=
run() {
  : >"$tmp/log"
  : >"$tmp/changed"
  echo 1000 >"$tmp/now"
  while [ $# -gt 0 ] && [ "$1" != "--" ]; do
    echo "$1" >>"$tmp/changed"
    shift
  done
  shift
  out=$(
    if [ -n "$script_tests" ]; then export CHECK_SCRIPT_TESTS=$script_tests; fi
    DOTNET="$tmp/dotnet" CHECK_CONTRACTS="$tmp/contracts" CHECK_CHANGED_FILES="${changed_list:-$tmp/changed}" CHECK_CLOCK="$tmp/clock" \
      STUB_DIR="$tmp/d" STUB_PINNED="$pinned" STUB_LOG="$tmp/log" STUB_CLOCK="$tmp/now" STUB_TICK="$tmp/tick" "$script" "$@" 2>"$tmp/err"
  )
  code=$?
}

# test_report_captured: what a red case shows under its FAIL line; the shared expect calls this hook (#1079 review).
test_report_captured() {
  test_report_tail stdout "${out-}"
  test_report_tail stderr "$(cat "$tmp/err" 2>/dev/null)"
}

ran() { grep -q -- "$1" "$tmp/log"; }

run src/Booking/Foo.cs --
[ "$(printf '%s\n' "$out" | grep -v -E '^[a-z]+  [0-9]+s$')" = "all checks green" ] && [ "$code" -eq 0 ]
expect "all green: prints 'all checks green' and exits 0, besides the seconds lines" [ "$?" -eq 0 ]
[ ! -s "$tmp/err" ]; expect "all green: nothing on stderr" [ "$?" -eq 0 ]
order=$(awk '$1 == "dotnet" { print $2; next } { print $1 }' "$tmp/log" | tr '\n' ' ')
[ "$order" = "restore build format contracts test " ]; expect "runs restore, build, format, contracts, test in that order (got: $order)" [ "$?" -eq 0 ]
ran "dotnet restore --locked-mode" && ran "dotnet build -c Release" && ran "dotnet format --verify-no-changes --no-restore" && ran "dotnet test -c Release --no-build"
expect "passes the CI flags: locked restore, Release build, verify-only format, test --no-build" [ "$?" -eq 0 ]
! ran "scripts.test.sh"; expect "a change outside tools/ and .github/ does not run the *.test.sh" [ "$?" -eq 0 ]

run src/Booking/Foo.cs -- --skip build
[ "$code" -eq 0 ] && ! ran "dotnet build"; expect "--skip build: the build does not run and the rest is green" [ "$?" -eq 0 ]

{
  echo "Build noise that is not an error"
  for i in $(seq 1 30); do echo "Foo$i.cs($i,1): error CS1002: ; expected"; done
} >"$tmp/d/build.out"
touch "$tmp/d/build.fail"
run src/Booking/Foo.cs --
fail_blocks=$(printf '%s\n' "$out" | grep -c '^FAIL ')
[ "$code" -eq 1 ] && [ "$fail_blocks" -eq 1 ] && printf '%s\n' "$out" | grep -q '^FAIL build'
expect "one failing check: exit 1 and one FAIL block that names it" [ "$?" -eq 0 ]
printf '%s\n' "$out" | grep -q 'dotnet build -c Release'; expect "the FAIL block shows the command" [ "$?" -eq 0 ]
printf '%s\n' "$out" | grep -q 'Foo1.cs(1,1): error CS1002'; expect "the FAIL block shows the first error lines" [ "$?" -eq 0 ]
[ "$(printf '%s\n' "$out" | grep -c 'error CS1002')" -le 15 ]; expect "the FAIL block shows at most 15 log lines" [ "$?" -eq 0 ]
case $out in *"Build noise"*) false ;; *) true ;; esac; expect "lines that are not errors are filtered out" [ "$?" -eq 0 ]
case $out in *"all checks green"*) false ;; *) true ;; esac; expect "a failure never prints 'all checks green'" [ "$?" -eq 0 ]
ran "dotnet format" && ran "contracts" && ran "dotnet test"; expect "later checks still run after a failure" [ "$?" -eq 0 ]

# A failing log far larger than a pipe buffer must still give its first error lines and let later checks run (no SIGPIPE under pipefail).
for i in $(seq 1 4000); do echo "Big$i.cs($i,1): error CS1002: ; expected"; done >"$tmp/d/build.out"
run src/Booking/Foo.cs --
[ "$code" -eq 1 ] && printf '%s\n' "$out" | grep -q 'Big1.cs(1,1): error CS1002' && ran "dotnet test"
expect "a large failing log still shows its first error lines and later checks still run" [ "$?" -eq 0 ]

printf 'Failed Foo.Tests.Bar [5 ms]\n  Error Message: boom\n' >"$tmp/d/test.out"
touch "$tmp/d/test.fail"
rm -f "$tmp/d/build.fail" "$tmp/d/build.out"
run src/Booking/Foo.cs --
printf '%s\n' "$out" | grep -q '^FAIL test' && printf '%s\n' "$out" | grep -q 'Failed Foo.Tests.Bar'
expect "a failing test shows its 'Failed ' line" [ "$?" -eq 0 ]

echo "no error pattern at all" >"$tmp/d/format.out"
touch "$tmp/d/format.fail"
rm -f "$tmp/d/test.fail" "$tmp/d/test.out"
run src/Booking/Foo.cs --
printf '%s\n' "$out" | grep -q '^FAIL format' && printf '%s\n' "$out" | grep -q 'no error pattern at all'
expect "a failure with no recognised error line shows the end of the log instead of nothing" [ "$?" -eq 0 ]

touch "$tmp/d/contracts.fail"
rm -f "$tmp/d/format.fail" "$tmp/d/format.out"
run src/Booking/Foo.cs --
[ "$code" -eq 1 ] && printf '%s\n' "$out" | grep -q '^FAIL contracts'; expect "a failing check-contracts.sh is a FAIL block named contracts" [ "$?" -eq 0 ]

rm -f "$tmp/d/contracts.fail"
run tools/dev/wait-ci.sh --
ran "scripts.test.sh"; expect "a change under tools/ runs the *.test.sh" [ "$?" -eq 0 ]
run .github/workflows/ci.yml --
ran "scripts.test.sh"; expect "a change under .github/ runs the *.test.sh" [ "$?" -eq 0 ]
run src/Booking/Foo.cs -- --all
ran "scripts.test.sh"; expect "--all runs the *.test.sh whatever changed" [ "$?" -eq 0 ]

touch "$tmp/d/scripts.test.sh.fail"
run tools/dev/wait-ci.sh --
[ "$code" -eq 1 ] && printf '%s\n' "$out" | grep -q '^FAIL scripts'; expect "a failing *.test.sh is a FAIL block named scripts" [ "$?" -eq 0 ]

run src/Booking/Foo.cs -- --skip scripts --all
! ran "scripts.test.sh" && [ "$code" -eq 0 ]; expect "--skip scripts beats --all" [ "$?" -eq 0 ]

run src/Booking/Foo.cs -- --skip nonsense
[ "$code" -eq 2 ] && [ -s "$tmp/err" ] && [ -z "$out" ]; expect "an unknown --skip name: usage error on stderr, exit 2, nothing run" [ "$?" -eq 0 ]

# The cases from here on are for #672. The case above that makes a script test fail leaves its marker, so clear it.
rm -f "$tmp/d/scripts.test.sh.fail"

# Seconds per step: each step prints its seconds on its line and the run ends with the total. The fake clock gives the numbers.
echo 3 >"$tmp/d/restore.secs"
echo 45 >"$tmp/d/build.secs"
echo 17 >"$tmp/d/format.secs"
echo 2 >"$tmp/d/contracts.secs"
echo 12 >"$tmp/d/test.secs"
run src/Booking/Foo.cs --
expected=$(printf '%s\n' "restore  3s" "build  45s" "format  17s" "contracts  2s" "test  12s" "total  79s" "all checks green")
[ "$out" = "$expected" ] && [ "$code" -eq 0 ]
expect "each step prints its seconds on its line, then the total, then 'all checks green'" [ "$?" -eq 0 ]

run src/Booking/Foo.cs -- --skip build
expected=$(printf '%s\n' "restore  3s" "format  17s" "contracts  2s" "test  12s" "total  34s" "all checks green")
[ "$out" = "$expected" ]; expect "a skipped step prints no seconds line and adds nothing to the total" [ "$?" -eq 0 ]

touch "$tmp/d/build.fail"
run src/Booking/Foo.cs --
[ "$code" -eq 1 ] && printf '%s\n' "$out" | grep -q '^build  45s$' && printf '%s\n' "$out" | grep -q '^total  79s$'
expect "a failing step still prints its seconds, and the run still ends with the total" [ "$?" -eq 0 ]
rm -f "$tmp/d/build.fail" "$tmp/d"/*.secs

# The new flag is in the usage line, in the usage errors and (for the red/green loop) in AGENTS.md.
run src/Booking/Foo.cs -- --bogus
[ "$code" -eq 2 ] && grep -q -- '--tests-for-changes' "$tmp/err"; expect "an unknown argument: the usage error on stderr lists --tests-for-changes" [ "$?" -eq 0 ]
run src/Booking/Foo.cs -- --skip nonsense
grep -q -- '--tests-for-changes' "$tmp/err"; expect "an unknown --skip name: the usage error lists --tests-for-changes" [ "$?" -eq 0 ]
grep -q -E '^# Usage: .*--tests-for-changes' "$script"; expect "the usage line in the header of check.sh lists --tests-for-changes" [ "$?" -eq 0 ]
before_push=$(grep -F '**Before every push:**' AGENTS.md)
printf '%s\n' "$before_push" | grep -q -- '--tests-for-changes' && printf '%s\n' "$before_push" | grep -q 'red/green' &&
  printf '%s\n' "$before_push" | grep -q 'not for the push'
expect "AGENTS.md, Before every push: --tests-for-changes is for the red/green loop, not for the push" [ "$?" -eq 0 ]

run src/BookingService/Foo.cs --
[ "$(grep -c '^dotnet test ' "$tmp/log")" -eq 1 ] &&
  ran '^dotnet test -c Release --no-build -v q -tl:off --blame-hang-timeout 5m --blame-hang-dump-type none --logger console;verbosity=minimal$'
expect "without --tests-for-changes the test step runs the unchanged command, once, whatever changed" [ "$?" -eq 0 ]

# --all needs no list of changed files, so check.sh doesn't read it (the git diff behind it takes seconds on a /mnt/c clone).
changed_list=$tmp/no-such-file
run src/Booking/Foo.cs -- --all
changed_list=
[ "$code" -eq 0 ] && [ "$(printf '%s\n' "$out" | tail -1)" = "all checks green" ]
expect "--all does not read the changed files" [ "$?" -eq 0 ]

# The SDK global.json pins (#1018): rollForward is disable (#47), so without it every step fails. check.sh says so first,
# in one line with the side-by-side install command, and runs nothing.
printf '%s\n' "9.0.304 [C:\\Program Files\\dotnet\\sdk]" "99.9.999 [C:\\Program Files\\dotnet\\sdk]" >"$tmp/d/sdks.out"
run src/Booking/Foo.cs --
[ "$code" -eq 2 ] && [ -z "$out" ] && [ ! -s "$tmp/log" ]
expect "SDK $pinned not installed: exit 2 and no step runs" [ "$?" -eq 0 ]
[ "$(wc -l <"$tmp/err")" -eq 1 ]; expect "SDK $pinned not installed: one line on stderr" [ "$?" -eq 0 ]
grep -q -F "dotnet-install.ps1 -Version $pinned" "$tmp/err" && grep -q -F "dotnet-install.sh --version $pinned" "$tmp/err"
expect "SDK $pinned not installed: the line has both install commands with the pinned version" [ "$?" -eq 0 ]
echo "$pinned.1 [/usr/share/dotnet/sdk]" >"$tmp/d/sdks.out"
run src/Booking/Foo.cs --
[ "$code" -eq 2 ]; expect "an SDK whose version only starts with $pinned is not the pinned one" [ "$?" -eq 0 ]
printf '%s\r\n' "9.0.304 [C:\\Program Files\\dotnet\\sdk]" "$pinned [C:\\Program Files\\dotnet\\sdk]" >"$tmp/d/sdks.out"
run src/Booking/Foo.cs --
[ "$code" -eq 0 ] && [ ! -s "$tmp/err" ]; expect "SDK $pinned in dotnet.exe's CRLF list: the checks run" [ "$?" -eq 0 ]
rm -f "$tmp/d/sdks.out"

# The cases below run in a scratch repo, so the mappings are tested against folders of their own: a copy of check.sh, three stub script
# tests and empty test project folders. Booking.Tests and BookingServiceX.Tests start like BookingService but are not tests/BookingService.*;
# FitLife.Contracts.Tests belongs to no src/ or libs/ folder.
repo=$tmp/repo
git init -q "$repo" >/dev/null 2>&1
mkdir -p "$repo/tools/ci" "$repo/tools/dev"
cp "$script" "$repo/tools/dev/check.sh"
cp "$tmp/stub" "$repo/tools/ci/alpha.test.sh"
cp "$tmp/stub" "$repo/tools/ci/beta.test.sh"
cp "$tmp/stub" "$repo/tools/dev/gamma.test.sh"
cp tools/ci/script-rules.sh "$repo/tools/ci/script-rules.sh" # check.sh asks it which scripts are sourced libraries (#682)
for project in BookingService.Tests BookingService.IntegrationTests IdentityService.Tests FitLife.Messaging.Tests \
  FitLife.Messaging.IntegrationTests FitLife.Contracts.Tests Booking.Tests BookingServiceX.Tests; do
  mkdir -p "$repo/tests/$project"
done
script=$repo/tools/dev/check.sh
script_tests=
# tested: the test projects the stub dotnet was asked to run (the last argument of each "dotnet test"), sorted.
tested() { grep '^dotnet test ' "$tmp/log" | awk '{ print $NF }' | sort; }
# ran_script_tests: the stub script tests that ran, sorted, on one line.
ran_script_tests() { grep -E '^(alpha|beta|gamma|lib)\.test\.sh' "$tmp/log" | awk '{ print $1 }' | sort | paste -s -d ' ' -; }

# --tests-for-changes (#672)
run src/BookingService/Foo.cs -- --tests-for-changes
[ "$code" -eq 0 ] && [ "$(tested)" = "$(printf '%s\n' tests/BookingService.IntegrationTests tests/BookingService.Tests)" ]
expect "--tests-for-changes: a changed src/BookingService/ runs tests/BookingService.* (unit and integration) and no other project" [ "$?" -eq 0 ]
[ "$(grep -c '^dotnet test -c Release --no-build -v q -tl:off --blame-hang-timeout 5m --blame-hang-dump-type none --logger console;verbosity=minimal tests/' "$tmp/log")" -eq 2 ]
expect "--tests-for-changes: each project runs with the options of the full test step" [ "$?" -eq 0 ]

run libs/FitLife.Messaging/Bar.cs -- --tests-for-changes
[ "$(tested)" = "$(printf '%s\n' tests/FitLife.Messaging.IntegrationTests tests/FitLife.Messaging.Tests)" ]
expect "--tests-for-changes: a changed libs/FitLife.Messaging/ runs tests/FitLife.Messaging.*" [ "$?" -eq 0 ]

run src/BookingService/A.cs src/BookingService/B.cs src/IdentityService/C.cs -- --tests-for-changes
[ "$(tested)" = "$(printf '%s\n' tests/BookingService.IntegrationTests tests/BookingService.Tests tests/IdentityService.Tests)" ]
expect "--tests-for-changes: several changed files and folders run each project once" [ "$?" -eq 0 ]

run docs/README.md -- --tests-for-changes
[ "$code" -eq 0 ] && [ -z "$(tested)" ] && printf '%s\n' "$out" | grep -q '^test  .*no test project' && ran "dotnet build" &&
  [ "$(printf '%s\n' "$out" | tail -1)" = "all checks green" ]
expect "--tests-for-changes: a change outside src/ and libs/ runs no test project and says so; the other steps still run" [ "$?" -eq 0 ]

run src/ReportService/Foo.cs -- --tests-for-changes
[ "$code" -eq 0 ] && [ -z "$(tested)" ] && printf '%s\n' "$out" | grep -q '^test  .*no test project'
expect "--tests-for-changes: a changed folder with no tests/<folder>.* project runs none and says so" [ "$?" -eq 0 ]

run src/BookingService/Foo.cs -- --tests-for-changes --skip test
[ "$code" -eq 0 ] && ran "dotnet build" && [ -z "$(tested)" ] && ! printf '%s\n' "$out" | grep -q '^test '
expect "--skip test beats --tests-for-changes: no test project runs and the other steps are green" [ "$?" -eq 0 ]

touch "$tmp/d/test.fail"
run src/BookingService/Foo.cs -- --tests-for-changes
[ "$code" -eq 1 ] && printf '%s\n' "$out" | grep -q '^FAIL test' && [ "$(grep -c '^dotnet test ' "$tmp/log")" -eq 2 ]
expect "--tests-for-changes: a failing project is a FAIL block named test, and the other projects still run" [ "$?" -eq 0 ]
rm -f "$tmp/d/test.fail"

# The scripts step runs only the tests of the changed scripts (#672).
full="alpha.test.sh beta.test.sh gamma.test.sh"
run tools/ci/alpha.sh --
[ "$(ran_script_tests)" = "alpha.test.sh" ]; expect "scripts: a changed tools/ci/alpha.sh runs only alpha.test.sh" [ "$?" -eq 0 ]
run tools/ci/alpha.test.sh --
[ "$(ran_script_tests)" = "alpha.test.sh" ]; expect "scripts: a changed alpha.test.sh runs itself, and only itself" [ "$?" -eq 0 ]
run tools/ci/alpha.sh tools/dev/gamma.sh --
[ "$(ran_script_tests)" = "alpha.test.sh gamma.test.sh" ]; expect "scripts: two changed scripts run their two tests, not the third" [ "$?" -eq 0 ]
run tools/ci/alpha.sh src/Booking/Foo.cs --
[ "$(ran_script_tests)" = "alpha.test.sh" ]; expect "scripts: a changed file outside tools/ and .github/ does not widen the run" [ "$?" -eq 0 ]
run .github/workflows/ci.yml --
[ "$(ran_script_tests)" = "$full" ]; expect "scripts: a changed workflow (nothing to map it to) runs the full set" [ "$?" -eq 0 ]
run tools/Analyzers/Team.Analyzers/Foo.cs --
[ "$(ran_script_tests)" = "$full" ]; expect "scripts: a changed file under tools/Analyzers runs the full set" [ "$?" -eq 0 ]
run tools/ci/nomap.sh --
[ "$(ran_script_tests)" = "$full" ]; expect "scripts: a changed script with no <name>.test.sh runs the full set" [ "$?" -eq 0 ]
run tools/ci/alpha.sh .github/workflows/ci.yml --
[ "$(ran_script_tests)" = "$full" ]; expect "scripts: one file that can't be mapped, among files that can, runs the full set" [ "$?" -eq 0 ]
run tools/ci/alpha.sh -- --all
[ "$(ran_script_tests)" = "$full" ]; expect "scripts: --all runs the full set whatever changed" [ "$?" -eq 0 ]

# A changed script that another script sources runs the full set: its own test cannot see the sourcing script break (review on #672).
cp "$tmp/stub" "$repo/tools/ci/lib.test.sh"
printf '. "$(dirname "$0")/lib.sh"\n' >"$repo/tools/ci/alpha.sh"
run tools/ci/lib.sh --
[ "$(ran_script_tests)" = "$full lib.test.sh" ]
expect "scripts: a changed script that another script sources runs the full set" [ "$?" -eq 0 ]

# The libraries script-rules.sh lists run the full set whether or not a line that sources them is found (#682). Here none is.
cp "$tmp/stub" "$repo/tools/ci/test-report.test.sh"
run tools/ci/test-report.sh --
[ "$(ran_script_tests)" = "$full lib.test.sh" ] && ran '^test-report\.test\.sh'
expect "scripts: a changed library listed in script-rules.sh, with a test of its own, runs the full set" [ "$?" -eq 0 ]
run tools/ci/services.sh --
[ "$(ran_script_tests)" = "$full lib.test.sh" ] && ran '^test-report\.test\.sh'
expect "scripts: a changed library with no test of its own runs the full set" [ "$?" -eq 0 ]
run tools/ci/alpha.sh --
[ "$(ran_script_tests)" = "alpha.test.sh" ] && ! ran '^test-report\.test\.sh'
expect "scripts: a script that is not a library still runs only its own test" [ "$?" -eq 0 ]
rm "$repo/tools/ci/script-rules.sh"
run tools/ci/alpha.sh --
[ "$(ran_script_tests)" = "$full lib.test.sh" ]
expect "scripts: when the list of libraries can't be read, the full set runs" [ "$?" -eq 0 ]

# --tests-for-changes: a changed test project runs itself (#682). tests/*.Testing is a shared library, not a test project.
mkdir -p "$repo/tests/FitLife.Contracts.Testing" "$repo/tests/postman"
run tests/BookingService.Tests/FooTests.cs -- --tests-for-changes
[ "$code" -eq 0 ] && [ "$(tested)" = "tests/BookingService.Tests" ]
expect "--tests-for-changes: a changed unit test project runs, and only it" [ "$?" -eq 0 ]
run tests/FitLife.Messaging.IntegrationTests/Sub/BarTests.cs tests/FitLife.Contracts.Tests/BazTests.cs -- --tests-for-changes
[ "$(tested)" = "$(printf '%s\n' tests/FitLife.Contracts.Tests tests/FitLife.Messaging.IntegrationTests)" ]
expect "--tests-for-changes: changed integration test projects, and ones with no src/ or libs/ folder, run themselves" [ "$?" -eq 0 ]
run src/BookingService/Foo.cs tests/BookingService.Tests/FooTests.cs -- --tests-for-changes
[ "$(tested)" = "$(printf '%s\n' tests/BookingService.IntegrationTests tests/BookingService.Tests)" ]
expect "--tests-for-changes: a project named by both its source folder and its own change runs once" [ "$?" -eq 0 ]
run tests/FitLife.Contracts.Testing/Table.cs tests/postman/a.json tests/Directory.Build.props tests/Gone.Tests/X.cs -- --tests-for-changes
[ "$code" -eq 0 ] && [ -z "$(tested)" ] && printf '%s\n' "$out" | grep -q '^test  .*no test project'
expect "--tests-for-changes: a shared library, other files under tests/ and a deleted project run no test project" [ "$?" -eq 0 ]

# dotnet format loads the newest SDK of its dotnet root, not global.json's (#884): with a newer SDK there, the format step
# runs through a temporary root that has only the pinned SDK. A fake root: its dotnet logs which SDKs its own root has.
fake_root=$tmp/dotnet-root
mkdir -p "$fake_root/sdk/$pinned" "$fake_root/sdk/99.9.999" "$fake_root/host" "$fake_root/shared"
touch "$fake_root/sdk/$pinned/marker"
cat >"$fake_root/dotnet" <<'STUB'
#!/usr/bin/env bash
if [ "$1" = --list-sdks ]; then
  for sdk in "$(dirname "$0")"/sdk/*; do echo "$(basename "$sdk") [$(dirname "$0")/sdk]"; done
  exit 0
fi
echo "dotnet $*" >>"$STUB_LOG"
if [ "$1" = format ]; then
  root=$(cd "$(dirname "$0")" && pwd)
  echo "format-root $root sdks: $(ls "$root/sdk" | tr '\n' ' ')" >>"$STUB_LOG"
fi
STUB
chmod +x "$fake_root/dotnet"
run_with_root() {
  : >"$tmp/log"
  echo 1000 >"$tmp/now"
  out=$(DOTNET="$fake_root/dotnet" CHECK_CONTRACTS="$tmp/contracts" CHECK_CHANGED_FILES="$tmp/changed" CHECK_CLOCK="$tmp/clock" \
    STUB_DIR="$tmp/d" STUB_PINNED="$pinned" STUB_LOG="$tmp/log" STUB_CLOCK="$tmp/now" STUB_TICK="$tmp/tick" tools/dev/check.sh 2>"$tmp/err")
  code=$?
}
# This repo's check.sh, not the fixture repo's above: it reads this repo's global.json
rm -f "$tmp"/d/*
echo src/Booking/Foo.cs >"$tmp/changed"
run_with_root
format_root=$(sed -n 's/^format-root \([^ ]*\) .*/\1/p' "$tmp/log")
[ "$code" -eq 0 ] && grep -q "^format-root .* sdks: $pinned \$" "$tmp/log" && [ -n "$format_root" ] && [ "$format_root" != "$fake_root" ]
expect "format: with a newer SDK in the dotnet root, dotnet format runs through a root with only the pinned SDK ($pinned)" [ "$?" -eq 0 ]
printf '%s\n' "$out" | grep -q "$pinned.*99\.9\.999"; expect "format: a line names the pinned SDK and the newer one" [ "$?" -eq 0 ]
[ -f "$fake_root/sdk/$pinned/marker" ] && [ -n "$format_root" ] && [ ! -e "$format_root" ]
expect "format: the temporary root is removed afterwards, and the pinned SDK it linked is left whole" [ "$?" -eq 0 ]
rm -rf "${fake_root:?}/sdk/99.9.999"
run_with_root
[ "$code" -eq 0 ] && grep -q "^format-root $fake_root sdks: $pinned \$" "$tmp/log" && ! printf '%s\n' "$out" | grep -q "$pinned.*99\.9\.999"
expect "format: without a newer SDK, dotnet format runs from the dotnet root as before" [ "$?" -eq 0 ]

if [ "$failures" -eq 0 ]; then echo "All check checks passed."; else echo "$failures check(s) failed."; fi
exit $((failures > 0))
