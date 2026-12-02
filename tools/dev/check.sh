#!/usr/bin/env bash
# Runs locally what CI's required .NET and script jobs will say, so a push is green the first time (issue #603).
# Usage: tools/dev/check.sh [--all] [--tests-for-changes] [--skip <name>]...
#   all checks pass: prints "all checks green", exit 0
#   otherwise: one FAIL block per failed check (its name, the command, at most 15 lines of the log), exit 1
#   bad arguments, a missing dotnet or a missing pinned SDK (global.json; the line names the install command, #1018):
#   message on stderr, exit 2
# Each check prints its seconds on its line (`test  12s`) and the run ends with the total (#672).
# Checks, in CI's order: restore (locked), build (Release), format (verify), contracts (tools/ci/check-contracts.sh),
# test, and scripts (the tools/ci/*.test.sh and tools/dev/*.test.sh). A failed check does not stop the later ones.
# scripts runs only when the change touches tools/ or .github/ (git diff against origin/develop, the working
# tree and untracked files), and then only the test of each changed script: <name>.test.sh for <name>.sh, a changed
# *.test.sh is its own. A changed file with no such test (a workflow, tools/Analyzers, a script without a test), a changed
# script that another tools/ script sources, or a changed library that tools/ci/script-rules.sh lists runs every
# *.test.sh; so does --all, which also forces scripts to run. --skip <name> leaves one check out; it beats --all.
# --tests-for-changes is for the red/green loop, the full run stays the pre-push run: test then runs only the projects of the
# changed src/<Svc>/ and libs/<Lib>/ folders, tests/<Svc>.* and tests/<Lib>.* (unit and integration, by name prefix), and a
# changed test project itself (tests/<name>.Tests or .IntegrationTests). Any other change, one to a shared tests/*.Testing
# library included, selects no test project, and when nothing is selected the line says so. Projects that belong to no
# src/ or libs/ folder (FitLife.Contracts.Tests, FitLife.Flows.IntegrationTests) run when their own files change, and in
# the full test step.
# The log filter is the one in AGENTS.md ("Test and CI logs"): `error [A-Z]+[0-9]+:` and `Failed ` lines; a log
# without such a line shows its last lines instead.
# dotnet is found as `dotnet`, or `dotnet.exe` on WSL; set DOTNET to override (the test stubs it).
# CHECK_CONTRACTS, CHECK_SCRIPT_TESTS (space-separated), CHECK_CHANGED_FILES (a file, one path per line) and CHECK_CLOCK
# (a command that prints the time in seconds) replace the contracts script, the *.test.sh list, the git diff and `date +%s`.
# Tests: tools/dev/check.test.sh
# Not here: anything that needs Docker (mutation, tdd-check, image scans); CI keeps those.
set -euo pipefail

run_all=0
tests_for_changes=0
skips=" "
while [ $# -gt 0 ]; do
  case $1 in
    --all) run_all=1 ;;
    --tests-for-changes) tests_for_changes=1 ;;
    --skip)
      case ${2-} in
        restore | build | format | contracts | test | scripts) skips="$skips$2 " ;;
        *)
          echo "usage: tools/dev/check.sh [--all] [--tests-for-changes] [--skip restore|build|format|contracts|test|scripts]..." >&2
          exit 2
          ;;
      esac
      shift
      ;;
    *)
      echo "usage: tools/dev/check.sh [--all] [--tests-for-changes] [--skip <name>]..." >&2
      exit 2
      ;;
  esac
  shift
done

root=$(git -C "$(dirname "$0")" rev-parse --show-toplevel) || exit 2
cd "$root"

dotnet_cmd=${DOTNET:-}
if [ -z "$dotnet_cmd" ]; then
  if command -v dotnet >/dev/null 2>&1; then
    dotnet_cmd=dotnet
  elif command -v dotnet.exe >/dev/null 2>&1; then
    dotnet_cmd=dotnet.exe
  elif [ -x "/mnt/c/Program Files/dotnet/dotnet.exe" ]; then
    dotnet_cmd="/mnt/c/Program Files/dotnet/dotnet.exe"
  else
    echo "dotnet not found: install the SDK in global.json, or set DOTNET" >&2
    exit 2
  fi
fi

# The SDK global.json pins, before anything else (#1018): rollForward is disable (#47: a lock file made with another SDK
# patch fails --locked-mode), so without that exact SDK every step would fail. --list-sdks works without it.
pinned=
if [ -f global.json ]; then
  pinned=$(sed -n -E 's/.*"version"[[:space:]]*:[[:space:]]*"([^"]+)".*/\1/p' global.json | head -n 1)
fi
if [ -n "$pinned" ] && ! "$dotnet_cmd" --list-sdks 2>/dev/null | tr -d '\r' | awk -v v="$pinned" '$1 == v { found = 1 } END { exit !found }'; then
  echo ".NET SDK $pinned (global.json) is not installed. Install it side by side, no admin, from https://dot.net/v1/: dotnet-install.ps1 -Version $pinned (Windows) or dotnet-install.sh --version $pinned (Linux, macOS); see tools/dev/README.md, Prerequisites" >&2
  exit 2
fi
contracts_cmd=${CHECK_CONTRACTS:-tools/ci/check-contracts.sh}
test_args=(-c Release --no-build -v q -tl:off --blame-hang-timeout 5m --blame-hang-dump-type none --logger "console;verbosity=minimal")

# The time in whole seconds.
now() {
  if [ -n "${CHECK_CLOCK-}" ]; then "$CHECK_CLOCK"; else date +%s; fi
}
started=$(now)

# The changed files, one path per line. --tests-for-changes and the scripts trigger need them; --all alone does not, and the
# git diff behind them takes seconds on a /mnt/c clone.
changed=
if [ "$tests_for_changes" -eq 1 ] || [ "$run_all" -eq 0 ]; then
  if [ -n "${CHECK_CHANGED_FILES-}" ]; then
    changed=$(cat "$CHECK_CHANGED_FILES")
  else
    changed=$({
      git diff --name-only origin/develop...HEAD 2>/dev/null || true
      git diff --name-only HEAD 2>/dev/null || true
      git ls-files --others --exclude-standard 2>/dev/null || true
    })
  fi
fi

# The test scripts run when the change touches tools/ or .github/.
touches_tools() {
  grep -q -E '^(tools|\.github)/' <<<"$changed"
}

log=$(mktemp)
trap 'rm -f "$log"' EXIT
failed=0
step_note= # a check may set it to add a note after its seconds

# check <name> <command...>: runs the command, keeps its log, prints its seconds and, when it fails, a FAIL block.
check() {
  local name=$1 began ok=0
  shift
  case $skips in *" $name "*) return 0 ;; esac
  step_note=
  began=$(now)
  if "$@" >"$log" 2>&1; then
    ok=1
  fi
  echo "$name  $(($(now) - began))s${step_note:+  $step_note}"
  if [ "$ok" -eq 1 ]; then
    return 0
  fi
  failed=1
  echo "FAIL $name"
  echo "  command: $*"
  # sed -n reads all its input, so a large log never ends the pipe early with SIGPIPE under pipefail.
  tr -d '\r' <"$log" | { grep -E -A15 '^\s*Failed |error [A-Z]+[0-9]+:' || true; } | sed -n '1,15s/^/  /p' >"$log.short"
  if [ ! -s "$log.short" ]; then
    tr -d '\r' <"$log" | tail -15 | sed 's/^/  /' >"$log.short"
  fi
  cat "$log.short"
  rm -f "$log.short"
}

# The test projects to run, each once and one per line: tests/<Svc>.* and tests/<Lib>.* of the changed src/<Svc>/ and
# libs/<Lib>/ folders, and each changed test project, named as tests/Directory.Build.props names them.
changed_test_projects() {
  local folder project
  {
    while IFS= read -r folder; do
      for project in tests/"$folder".*/; do
        if [ -d "$project" ]; then echo "${project%/}"; fi
      done
    done < <(sed -n -E 's#^(src|libs)/([^/]+)/.*#\2#p' <<<"$changed")
    while IFS= read -r project; do
      if [ -d "$project" ]; then echo "$project"; fi
    done < <(sed -n -E 's#^(tests/[^/]+\.(Tests|IntegrationTests))/.*#\1#p' <<<"$changed")
  } | sort -u
}

# The test step of --tests-for-changes: one dotnet test per project, every project even when one fails.
run_changed_tests() {
  local project status=0
  if [ -z "$test_projects" ]; then
    step_note="no test project for the changed files"
    return 0
  fi
  while IFS= read -r project; do
    "$dotnet_cmd" test "${test_args[@]}" "$project" </dev/null || status=1
  done <<<"$test_projects"
  return $status
}

# Whether another script under tools/ sources this one: a changed script's own test cannot see a sourcing script break.
sourced_by_other() {
  local file=$1 base other sourced
  base=$(basename "$file")
  for other in tools/ci/*.sh tools/dev/*.sh; do
    [ "$other" = "$file" ] && continue
    [ -f "$other" ] || continue
    sourced=$(grep -E '^[[:space:]]*(\.|source)[[:space:]]' "$other") || continue
    case $sourced in *"$base"*) return 0 ;; esac
  done
  return 1
}

# The script tests to run, one per line: every one with --all, and the same when a changed file under tools/ or .github/ has
# no test of its own or is a sourced library; else the test of each changed script.
select_script_tests() {
  local all test file libraries wanted=
  all=$(for test in ${CHECK_SCRIPT_TESTS:-tools/ci/*.test.sh tools/dev/*.test.sh}; do echo "$test"; done)
  # script-rules.sh holds the one list of sourced libraries. Without it a library can't be told apart, so everything runs.
  if [ "$run_all" -eq 1 ] || ! libraries=$(tools/ci/script-rules.sh --libraries); then
    echo "$all"
    return 0
  fi
  while IFS= read -r file; do
    case $file in
      tools/* | .github/*) ;;
      *) continue ;;
    esac
    case $file in
      *.test.sh) test=$file ;;
      *.sh) test=${file%.sh}.test.sh ;;
      *) test= ;;
    esac
    if [ -z "$test" ] || ! grep -q -x -F -- "$test" <<<"$all"; then
      echo "$all"
      return 0
    fi
    if grep -q -x -F -- "$file" <<<"$libraries" || sourced_by_other "$file"; then
      echo "$all"
      return 0
    fi
    wanted="$wanted$test"$'\n'
  done <<<"$changed"
  while IFS= read -r test; do
    if grep -q -x -F -- "$test" <<<"$wanted"; then echo "$test"; fi
  done <<<"$all"
}

# Prints nothing for a passing test; for a failing one a "Failed <test>" line (the log filter finds it) and its first FAIL or error lines.
run_script_tests() {
  local test status=0 test_log
  test_log=$(mktemp)
  while IFS= read -r test; do
    if ! "$test" </dev/null >"$test_log" 2>&1; then
      status=1
      echo "Failed $test"
      { grep -E -m3 'FAIL|[Ee]rror' "$test_log" || tail -3 "$test_log"; } | sed 's/^/  /'
    fi
  done < <(select_script_tests)
  rm -f "$test_log"
  return $status
}

# dotnet format loads the projects with the newest SDK of its dotnet root, not the one global.json pins (#884): with a newer
# SDK there, the Razor source generator gives the portal no code and the analyzers call its code-behind unused. So when the
# root has a newer SDK, the format step runs through a temporary root with the same dotnet, host, shared and packs and only
# the pinned SDK, each folder linked, not copied (a directory junction on Windows). It is removed link by link afterwards,
# so nothing is deleted through a link. CI installs only the pinned SDK, so there it never happens.
format_cmd=("$dotnet_cmd")
format_root=
on_windows() { [ -n "${WINDIR:-}" ] && command -v cygpath >/dev/null 2>&1; }
link_dir() { # link_dir <target> <link>
  if on_windows; then
    MSYS2_ARG_CONV_EXCL='*' cmd.exe /c mklink /J "$(cygpath -w "$2")" "$(cygpath -w "$1")" >/dev/null
  else
    ln -s "$1" "$2"
  fi
}
unlink_dir() { # unlink_dir <link>: removes the link only, never what it points at
  if on_windows; then
    MSYS2_ARG_CONV_EXCL='*' cmd.exe /c rmdir "$(cygpath -w "$1")" >/dev/null
  else
    rm "$1"
  fi
}
remove_format_root() {
  [ -n "$format_root" ] || return 0
  local entry
  for entry in "$format_root"/* "$format_root/sdk"/*; do
    if [ -L "$entry" ] || { on_windows && [ -d "$entry" ] && [ "$entry" != "$format_root/sdk" ]; }; then unlink_dir "$entry"; fi
  done
  rm -f "$format_root"/dotnet "$format_root"/dotnet.exe
  rmdir "$format_root/sdk" "$format_root" 2>/dev/null || true
  format_root=
}
trap 'rm -f "$log"; remove_format_root' EXIT
dotnet_path=$(command -v "$dotnet_cmd" 2>/dev/null || true)
dotnet_dir=
if [ -n "$dotnet_path" ]; then
  dotnet_dir=$(cd "$(dirname "$(readlink -f "$dotnet_path" 2>/dev/null || echo "$dotnet_path")")" 2>/dev/null && pwd) || dotnet_dir=
fi
newest=
if [ -n "$pinned" ] && [ -n "$dotnet_dir" ] && [ -d "$dotnet_dir/sdk/$pinned" ]; then
  newest=$(for sdk in "$dotnet_dir"/sdk/[0-9]*.[0-9]*.[0-9]*; do [ -d "$sdk" ] && basename "$sdk"; done |
    sort -t. -k1,1n -k2,2n -k3,3n | tail -n 1)
fi
case $skips in *" format "*) newest= ;; esac
if [ -n "$newest" ] && [ "$newest" != "$pinned" ]; then
  format_root=$(mktemp -d)
  mkdir "$format_root/sdk"
  for entry in "$dotnet_dir"/*; do
    name=$(basename "$entry")
    if [ -d "$entry" ] && [ "$name" != sdk ]; then link_dir "$entry" "$format_root/$name"; fi
  done
  link_dir "$dotnet_dir/sdk/$pinned" "$format_root/sdk/$pinned"
  dotnet_exe=$(basename "$dotnet_path")
  cp "$dotnet_dir/$dotnet_exe" "$format_root/$dotnet_exe"
  root_for_dotnet=$format_root
  if on_windows; then root_for_dotnet=$(cygpath -w "$format_root"); fi
  format_cmd=(env DOTNET_ROOT="$root_for_dotnet" PATH="$format_root:$PATH" "$format_root/$dotnet_exe")
  echo "format runs with SDK $pinned only: $newest is newer, and dotnet format would load it (#884)"
fi

check restore "$dotnet_cmd" restore --locked-mode
check build "$dotnet_cmd" build -c Release --no-restore -v q -clp:NoSummary -tl:off
check format "${format_cmd[@]}" format --verify-no-changes --no-restore
remove_format_root
check contracts "$contracts_cmd"
if [ "$tests_for_changes" -eq 1 ]; then
  test_projects=$(changed_test_projects)
  check test run_changed_tests
else
  check test "$dotnet_cmd" test "${test_args[@]}"
fi
if [ "$run_all" -eq 1 ] || touches_tools; then
  check scripts run_script_tests
fi

echo "total  $(($(now) - started))s"
[ "$failed" -eq 0 ] || exit 1
echo "all checks green"
