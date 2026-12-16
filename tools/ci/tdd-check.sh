#!/usr/bin/env bash
# tdd-check: checks mechanically that a PR's tests depend on its change (docs/TECHNICAL_REFERENCE.md section 6).
#
# A feature PR (the default):
#   1. Production code changed  -> test code changed too.
#   2. No added skip markers    (NUnit [Ignore], [Explicit], IgnoreReason, Assert.Ignore, Assert.Inconclusive, Assume.).
#                               A marker inside a string literal (test data such as [TestCase("Assert.Ignore(\"x\");")]) is not
#                               a skipped test: the added lines are matched with their string literals emptied (#380).
#   3. No test removed          (the test run lists no fewer test cases than on the base: the cases come from
#                               LIST_CMD, `dotnet test --list-tests` by default, not from counting attributes, so
#                               merging [TestCase] lines into one [TestCaseSource] keeps the count, #46).
#                               When a side's list names its test projects, each project is listed once more
#                               on its own, on both sides, and those counts decide (#923), whichever side is
#                               short (#948: a short base list could hide a test the PR removes). A project
#                               with no cases on one side fails as an incomplete list, naming the project,
#                               not as removed tests. Each side also lists the projects only the other side's
#                               list names, so a list run that loses a project's "Test run for" line (while
#                               still counting its cases) cannot drop it from that side (#1207). A project
#                               whose DLL is missing on that side is one the PR added or removed and is
#                               skipped; one whose DLL exists must list, and a count of 0 is an incomplete
#                               list. A per-project sum short of the side's own list is also an incomplete
#                               list, and when the sums differ both sides' per-project counts are printed.
#                               A PR that changes no file under TEST_DIR (added, modified, deleted or moved)
#                               cannot remove a test, so it lists nothing (#1223). The base's list run does not
#                               audit packages (BASE_LIST_ARGS, #1393), so an advisory published after the base
#                               was merged doesn't stop the PR that fixes it; the PR's own run still audits.
#   4. Red on base              the PR's tests fail without the change (production code reset to the base
#                               branch, tests kept). That they pass with it is the required `test` job's
#                               proof on the same head, so the head is not run here (#1225).
#                               A test that no longer compiles on base counts as red. A run that stops before
#                               any test is built (no project found, restore error: SETUP_ERRORS) does not.
#
# Comment-only changes (#361): a production file whose code lines (every line except blank ones and ones made
# only of comments, found with /* */ state tracked over the whole file) are the same on base and head is not
# production code for checks 1 and 4: a comment can't make a test go red. Any other change counts, so #if and
# #pragma lines, and code with a trailing // comment added, still do.
# A file with a multi-line string (#484): code_lines resets its string state on every line, so a line inside a raw
# string (""") or a verbatim string (@", $@" or @$") that starts with // would be read as a comment. A file whose base or head
# version contains """, @" or @$" ($@" holds @") is therefore always treated as changed, never as comment-only. (A coarse rule: it also
# matches a """ or @" in a comment or a one-line verbatim string, which only means a needless test requirement.)
#
# A refactoring PR (label "refactor" in PR_LABELS, METHODOLOGY section 8) changes structure, not behaviour:
#   R1. No file under TEST_DIR changes (added, modified, deleted or moved).
#   R2. The tests pass.
#
# What it does not prove:
#   - The order of work. A test written after the code also fails on base, so the check proves that the
#     tests depend on the change, not that they came first. The optional red:/green: commits
#     (METHODOLOGY section 2) are the evidence of order.
#   - That every change is tested. Only the suite's exit code on base is checked, so one red test lets any
#     amount of untested production code through. And a compile error counts as red, so a PR that adds a
#     new project under src/ always passes check 4. Stryker (section 6) is meant to cover weak tests.
#   - That no test case disappeared without a file under TEST_DIR changing. Dropping a test project from the
#     solution, or excluding test files in Directory.Build.props, removes cases while check 3 skips (#1223).
#
#        SRC_DIR may list several production directories, separated by spaces (src/ libs/).
#        LIST_CMD lists the test cases (default "$TEST_CMD --list-tests -v q"): it must print the line
#        "The following Tests are available:" and then one test case per line, indented four spaces, the
#        way `dotnet test --list-tests` does.
# Usage: BASE_SHA=<base commit> [PR_LABELS=<label,label>] tools/ci/tdd-check.sh
#        On a label event also EVENT_ACTION, EVENT_LABEL, PR_HEAD_SHA, GITHUB_REPOSITORY and GH_TOKEN (issue #136).
#        (run from the repo root; compares BASE_SHA...HEAD)
set -uo pipefail
. "$(dirname "${BASH_SOURCE[0]}")/code-lines.sh"

: "${BASE_SHA:?Set BASE_SHA to the base branch commit}"
HEAD_SHA="${HEAD_SHA:-HEAD}"
TEST_CMD="${TEST_CMD:-dotnet test -c Release}"
# The command that lists the test cases of a checkout for check 3 (#46): the same run with --list-tests,
# and quiet so the projects' build output doesn't interleave with the names.
LIST_CMD="${LIST_CMD:-$TEST_CMD --list-tests -v q}"
# Added to the base's solution list run only (#1393): it only counts tests, so it skips NuGet's audit, and an
# advisory published after the base was merged doesn't fail its restore. A global property, because
# Directory.Build.props sets NuGetAudit itself. The PR's own list run and the required restore job still audit.
BASE_LIST_ARGS="${BASE_LIST_ARGS--p:NuGetAudit=false}"
# SRC_DIR is one directory or several, separated by spaces (src/ libs/): all of them are production code.
SRC_DIR="${SRC_DIR:-src/}"
read -r -a src_dirs <<< "$SRC_DIR"
TEST_DIR="${TEST_DIR:-tests/}"
# Blazor markup (.razor) is production code like .cs (#1276): a markup change needs a test that is red on base.
SRC_FILE_REGEX="${SRC_FILE_REGEX:-\.(cs|razor)$}"
TEST_FILE_REGEX="${TEST_FILE_REGEX:-\.cs$}"
# Errors that stop the test run before anything is built: no project or solution found, or a failed restore.
default_setup_errors='error (MSB1003|MSB1009|NU1[0-9]{3}):'
SETUP_ERRORS="${SETUP_ERRORS:-$default_setup_errors}"
# Check 2 empties string literals before it looks for a marker: @"..." (a doubled "" is a quote) and "..." (\" is a quote).
STRING_LITERALS='s/@"([^"]|"")*"/""/g; s/"([^"\\]|\\.)*"/""/g'
SKIP_MARKERS="${SKIP_MARKERS:-[[,][[:space:]]*(Ignore|Explicit)\b|\bIgnoreReason\b|Assert\.(Ignore|Inconclusive)|\bAssume\.}"
PR_LABELS="${PR_LABELS:-}"

failed=0
# The failure is an annotation and the first line of the job summary, ahead of any compiler output (#133)
fail() {
  echo "::error::tdd-check: $1"
  failed=1
  if [[ -n "${GITHUB_STEP_SUMMARY:-}" ]]; then echo "- **tdd-check:** $1" >> "$GITHUB_STEP_SUMMARY"; fi
}

# A label event other than "refactor" (issue #136). Labels don't change what tdd-check checks, except refactor,
# so the result of the last completed tdd-check run on the PR's head commit stands: report it again instead of
# running the suite twice more. The check still reports on this run (a skipped required check counts as passing),
# and a label can't turn a failing check green. Without an earlier result, or while another tdd-check run on this
# commit is still going (it may decide the result), run in full.
EVENT_ACTION="${EVENT_ACTION:-}"
EVENT_LABEL="${EVENT_LABEL:-}"
if [[ $EVENT_ACTION == labeled || $EVENT_ACTION == unlabeled ]] && [[ $EVENT_LABEL != refactor ]]; then
  : "${PR_HEAD_SHA:?Set PR_HEAD_SHA to the head commit of the PR}" "${GITHUB_REPOSITORY:?Set GITHUB_REPOSITORY to owner/repo}"
  runs=$(gh api "repos/$GITHUB_REPOSITORY/commits/$PR_HEAD_SHA/check-runs?check_name=${CHECK_NAME:-tdd-check}&filter=all" 2>/dev/null || true)
  # This run itself is one of the runs still going
  going=$(jq '[.check_runs[]? | select(.status != "completed")] | length' <<<"$runs" 2>/dev/null || echo 0)
  last=$(jq -r '[.check_runs[]? | select(.status == "completed" and (.conclusion == "success" or .conclusion == "failure"))]
               | sort_by(.completed_at) | last | .conclusion // ""' <<<"$runs" 2>/dev/null || true)
  if (( going > 1 )); then
    echo "Label \"$EVENT_LABEL\" $EVENT_ACTION, but another tdd-check run on this commit is still going: running in full."
  elif [[ $last == success ]]; then
    echo "Label \"$EVENT_LABEL\" $EVENT_ACTION: it doesn't change tdd-check, so this run reports the last tdd-check result on this commit again: success."
    exit 0
  elif [[ $last == failure ]]; then
    fail "the last tdd-check run on this commit failed, and label \"$EVENT_LABEL\" doesn't change that. See that run for the reason."
    exit 1
  else
    echo "Label \"$EVENT_LABEL\" $EVENT_ACTION, but there is no earlier tdd-check result on this commit: running in full."
  fi
fi

# Files added or modified by the PR under directories, filtered by a regex: changed_files <regex> <dir>... Renames count as delete + add.
changed_files() { git diff --name-only --no-renames --diff-filter=AM "$BASE_SHA...$HEAD_SHA" -- "${@:2}" | grep -E "$1" || true; }

# Production files whose code lines changed (#361). A file whose only change is blank or comment lines is not.
# The base and the head version are compared as code lines, so the comment state is known (a -U0 hunk can't
# tell a "* operand;" continuation line from the middle of a block comment).
code_changed_files() {
  local file
  while IFS= read -r file; do
    [[ -n $file ]] || continue
    if has_multiline_string "$BASE_SHA" "$file" || has_multiline_string "$HEAD_SHA" "$file"; then
      echo "$file"
    elif ! diff -q <(git show "$BASE_SHA:$file" 2>/dev/null | code_lines) <(git show "$HEAD_SHA:$file" | code_lines) >/dev/null; then
      echo "$file"
    fi
  done <<< "$1"
}

# Number of test cases the suite lists in a directory (#46). The list command builds the tests, so several
# [TestCase] lines merged into one [TestCaseSource] with the same cases keeps the count, while a case that
# is really deleted lowers it. dotnet prints each case as a four-space-indented line, interleaved with the
# test projects' output (other indentations); only the four-space lines are counted, and a run without the
# "The following Tests are available:" line fails rather than counting 0. The output is kept in <output file>,
# and on failure in $list_error_file for the message. With <dll>, only that test project is listed (#923).
list_tests() { # list_tests <dir> <output file> [dll]; LIST_ARGS (split on spaces) is added to the command
  local count
  # shellcheck disable=SC2086 # LIST_CMD and LIST_ARGS are commands with arguments, split on purpose
  if ! (cd "$1" && $LIST_CMD ${3:+"$3"} ${LIST_ARGS:-}) > "$2" 2>&1; then cp "$2" "$list_error_file"; return 1; fi
  count=$(awk '/^The following Tests are available:/ { header = 1 }
               /^    [^ ]/ { n++ }
               END { print (header ? n + 0 : -1) }' "$2")
  if (( count < 0 )); then cp "$2" "$list_error_file"; return 1; fi
  echo "$count"
}

# The test projects a solution list run names (#923). It builds and lists the projects in parallel, so its
# "Test run for <path>/<Project>.dll" lines are not next to their cases (#928): the projects come from those
# lines. Prints each DLL once, relative to <dir> when it is under it, so the other side can list the same
# project in its own copy (#948).
project_dlls() { # project_dlls <dir> <solution list output>
  local root; root=$(cd "$1" && pwd)
  sed -n 's/^Test run for \(.*\.dll\) (.*$/\1/p' "$2" | awk '!seen[$0]++' | while IFS= read -r dll; do
    echo "${dll#"$root"/}"
  done
}

# The cases of each test project, listed one project at a time (#923): each DLL is listed on its own (already
# built, so a second or two each). A DLL that only the other side's list names is listed here too (#1207): a
# parallel solution list can lose a project's "Test run for" line while still counting its cases, so the other
# side's list recovers it. A project the PR really adds or removes has no DLL on one side, so it is skipped
# there; when the DLL exists, a listing error fails the count, and a project that lists no case is recorded
# with 0 so it fails as an incomplete list rather than vanishing. Writes "<project> <cases>" lines to <counts
# file> and prints the sum.
project_counts() { # project_counts <dir> <DLLs, one per line> <counts file> [the other side's DLLs]
  local dll path n sum=0 out; out=$(mktemp)
  # This side's own projects first, then the ones only the other side's list names (#1207).
  while IFS= read -r dll; do
    [[ -n $dll ]] || continue
    if ! grep -qxF -- "$dll" <<<"$2"; then
      # Only the other side's list names it: skip it when this side has no such DLL (the PR added or
      # removed the project). The path is absolute only when it was not under the listed directory.
      if [[ $dll == /* ]]; then path=$dll; else path=$1/$dll; fi
      [[ -f $path ]] || continue
    fi
    if ! n=$(list_tests "$1" "$out" "$dll"); then rm -f "$out"; return 1; fi
    echo "$(basename "$dll" .dll) $n" >> "$3"
    sum=$((sum + n))
  done < <(printf '%s\n' "$2" "${4:-}" | awk 'NF && !seen[$0]++')
  rm -f "$out"
  echo "$sum"
}

# The per-project cases of one side, indented, for the log (#1207).
print_counts() { # print_counts <heading> <counts file>
  echo "$1"
  if [[ -s "$2" ]]; then sed 's/^/  /' "$2"; else echo "  (no test project named)"; fi
}

# Test projects that list no case on one side and cases on the other (#923): a list run that lost them, not
# a PR that removed them. A project missing from one side's list (deleted or added) is not one of them.
incomplete_projects() { # incomplete_projects <base counts> <head counts>
  awk 'NR == FNR { base[$1] = $2; next }
       ($1 in base) && (base[$1] == 0) != ($2 == 0) { print "  " $1 " listed " base[$1] " cases on base and " $2 " in the PR" }' "$1" "$2"
}

# Refactoring PR: tests unchanged and green, nothing else.
if [[ ",$PR_LABELS," == *",refactor,"* ]]; then
  echo "Refactoring PR (label \"refactor\"): the tests under $TEST_DIR must not change and must pass."
  touched_tests=$(git diff --name-only "$BASE_SHA...$HEAD_SHA" -- "$TEST_DIR")
  if [[ -n "$touched_tests" ]]; then
    fail "the PR has the refactor label but changes files under $TEST_DIR (METHODOLOGY section 8):"; echo "$touched_tests"
  fi
  echo "::group::Tests (must pass)"
  $TEST_CMD; green=$?
  echo "::endgroup::"
  (( green == 0 )) || fail "the tests fail, so the refactoring changes behaviour."
  if (( failed == 0 )); then echo "tdd-check passed."; fi
  exit "$failed"
fi

src_changes=$(code_changed_files "$(changed_files "$SRC_FILE_REGEX" "${src_dirs[@]}")")
test_changes=$(changed_files "$TEST_FILE_REGEX" "$TEST_DIR")

echo "Production files changed:"; echo "${src_changes:-  (none)}"
echo "Test files changed:";       echo "${test_changes:-  (none)}"

# 1. Production code needs tests.
if [[ -n "$src_changes" && -z "$test_changes" ]]; then
  fail "production code under $SRC_DIR changed, but no test under $TEST_DIR was added or changed."
fi

# 2. No new skip markers, in test files only (a README may describe [Ignore] without using it).
skipped=""
if [[ -n "$test_changes" ]]; then
  test_files=()
  while IFS= read -r file; do test_files+=("$file"); done <<< "$test_changes"
  skipped=$(git diff -U0 --no-renames "$BASE_SHA...$HEAD_SHA" -- "${test_files[@]}" | grep -E '^\+[^+]' | sed -E "$STRING_LITERALS" | grep -E "$SKIP_MARKERS" || true)
fi
if [[ -n "$skipped" ]]; then
  fail "the PR adds skipped tests:"; echo "$skipped"
fi

# A temporary worktree, for the base test list (#46) and the red-on-base run (#4). Removed on every way
# out: the normal path, a failure, and an interrupt (#479).
worktree=""
remove_worktree() { [[ -n "${worktree:-}" ]] && { git worktree remove --force "$worktree" 2>/dev/null; rm -rf "$worktree"; worktree=""; }; }
trap 'remove_worktree; rm -f "${list_error_file:-}" "${head_list:-}" "${base_list:-}" "${head_counts:-}" "${base_counts:-}"' EXIT
trap 'remove_worktree; exit 130' INT TERM

# 3. No test removed. The count comes from the test run (#46), not from the attributes, so merging several
# [TestCase] lines into one [TestCaseSource] with the same cases keeps it. The base's tests are listed in a
# worktree at the base commit. A PR that changes no file under TEST_DIR (added, modified, deleted or moved)
# cannot remove a test, so it skips both list runs (#1223). A failed diff counts as touched: fail closed.
touched_tests=$(git diff --name-only --no-renames "$BASE_SHA...$HEAD_SHA" -- "$TEST_DIR") || touched_tests="?"
if [[ -z "$touched_tests" ]]; then
  echo "Check 3 skipped: the PR changes no file under $TEST_DIR, so no test can be removed."
else
  list_error_file=$(mktemp)
  head_list=$(mktemp); base_list=$(mktemp); head_counts=$(mktemp); base_counts=$(mktemp)
  if ! head_tests=$(list_tests . "$head_list"); then
    fail "the tests could not be listed in the PR ($LIST_CMD failed or printed no test list), so the test count is not proven."
    head_tests=""
  fi
  base_tests=""
  worktree=$(mktemp -d)
  if git worktree add --quiet --detach "$worktree" "$BASE_SHA"; then
    if ! base_tests=$(LIST_ARGS=$BASE_LIST_ARGS list_tests "$worktree" "$base_list"); then
      list_error=$(grep -Eo "$SETUP_ERRORS" "$list_error_file" | head -1 || true)
      fail "the tests could not be listed on the base commit (${list_error:-$LIST_CMD failed or printed no test list}), so the test count is not proven."
      base_tests=""
    fi
    # Either list may be a run that lost part of its output (#923, PR #921): a short PR list looks like removed
    # tests, and a short base list hides tests the PR removes (#948). So each test project is listed once more on
    # its own, on both sides, and those counts decide. Each side also lists the projects only the other side's
    # list names (#1207), so a lost "Test run for" line cannot drop a project from one side's sum. When neither
    # list names one, the totals stay.
    head_dlls=$(project_dlls . "$head_list"); base_dlls=$(project_dlls "$worktree" "$base_list")
    if [[ -n "$head_tests" && -n "$base_tests" ]] && [[ -n "$head_dlls" || -n "$base_dlls" ]]; then
      echo "Tests on base: $base_tests, tests in the PR: $head_tests. Listing each test project on its own."
      full_head=$head_tests; full_base=$base_tests
      if ! { head_tests=$(project_counts . "$head_dlls" "$head_counts" "$base_dlls") \
             && base_tests=$(project_counts "$worktree" "$base_dlls" "$base_counts" "$head_dlls"); }; then
        fail "a test project could not be listed on its own ($LIST_CMD <dll> failed or printed no test list), so the test count is not proven."
        head_tests=""
      fi
    fi
  else
    fail "could not create a worktree at the base commit, so the test count is not proven."
  fi
  remove_worktree
  rm -f "$list_error_file" "$head_list" "$base_list"
  if [[ -n "$head_tests" && -n "$base_tests" ]]; then
    echo "Tests on base: $base_tests, tests in the PR: $head_tests"
    incomplete=$(incomplete_projects "$base_counts" "$head_counts")
    # A per-project sum below the side's own full list means a project was never listed (#1207): the count is
    # not proven, so this is an incomplete list (re-run the job), not removed tests.
    short=""
    if [[ -n "${full_head:-}" ]] && (( head_tests < full_head )); then short+="head "; fi
    if [[ -n "${full_base:-}" ]] && (( base_tests < full_base )); then short+="base "; fi
    if (( head_tests != base_tests )) || [[ -n "$short" ]]; then
      print_counts "Per-project cases on base (sum $base_tests${full_base:+, full list $full_base}):" "$base_counts"
      print_counts "Per-project cases in the PR (sum $head_tests${full_head:+, full list $full_head}):" "$head_counts"
    fi
    if [[ -n "$incomplete" || -n "$short" ]]; then
      fail "the test list is incomplete, so the test count is not proven: a test project listed no cases on one side or was never listed. Re-run the job."
      echo "$incomplete"
      [[ -z "$short" ]] || echo "  the per-project sum is short of the full list on: ${short% }"
    elif (( head_tests < base_tests )); then
      fail "the PR removes tests ($base_tests on base, $head_tests in the PR)."
    fi
  fi
  rm -f "$head_counts" "$base_counts"
fi

# 4. Red without the change. Only meaningful when production code changed. Green with the change is the
# required `test` job's, on the same head (develop and main both require it), so it isn't run again here (#1225).
if [[ -n "$src_changes" ]]; then
  # Fail closed: if the base copy can't be set up, red on base is not proven, so the check fails.
  # Only the test run itself may fail (including a compile error on base), and that counts as red.
  worktree=$(mktemp -d)
  if git worktree add --quiet --detach "$worktree" "$HEAD_SHA"; then
    (
      cd "$worktree" || exit 1
      # Every production directory goes back to the base branch together (src/ and libs/), so a test that
      # depends on a change in any of them is red. Tests and everything else stay as in the PR.
      for dir in "${src_dirs[@]}"; do
        rm -rf "$dir"
        if git cat-file -e "$BASE_SHA:$dir" 2>/dev/null; then git checkout --quiet "$BASE_SHA" -- "$dir" || exit 1; fi
      done
      echo "::group::Tests without the change (must fail)"
      # This run is meant to fail, often to compile. Its output is indented, so setup-dotnet's csc problem
      # matcher (lines that start with a file name) doesn't make its errors annotations (#133). The file keeps
      # the raw output for the setup-error check below.
      $TEST_CMD 2>&1 | tee "$worktree/.tdd-check-output" | sed 's/^/  | /'; echo "${PIPESTATUS[0]}" > "$worktree/.tdd-check-exit"
      echo "::endgroup::"
    )
    red=$(cat "$worktree/.tdd-check-exit" 2>/dev/null || echo missing)
    setup_error=$(grep -Eo "$SETUP_ERRORS" "$worktree/.tdd-check-output" 2>/dev/null | head -1 || true)
    remove_worktree
    if [[ "$red" == missing ]]; then
      fail "could not prepare the base copy of the code, so red on base is not proven."
    elif [[ -n "$setup_error" ]]; then
      fail "the run without the change failed before any test ran ($setup_error), so red on base is not proven. Check SRC_DIR, TEST_DIR and TEST_CMD."
    elif (( red == 0 )); then
      fail "the PR's tests also pass without the production change, so they don't test it."
    fi
  else
    fail "could not create a worktree for the red-on-base run, so red on base is not proven."
  fi
fi

if (( failed == 0 )); then echo "tdd-check passed."; fi
exit "$failed"
