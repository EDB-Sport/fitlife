#!/usr/bin/env bash
# Tests for tools/ci/tdd-check.sh and its workflow (issue #43).
# Each case builds a small fixture repo (a base commit and a PR commit) and runs the check on it.
# The fixture's test suite is a stand-in for `dotnet test`: every `// needs: <word>` line in
# tests/ must appear somewhere under src/ or libs/, so a test "fails on base" when its word isn't there yet.
# Usage: tools/ci/tdd-check.test.sh   (exit code 0 = all cases pass)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
check="$here/tdd-check.sh"
workflow="$here/../../.github/workflows/tdd-check.yml"
failures=0
tmp_root=$(mktemp -d)
trap 'rm -rf "$tmp_root"' EXIT

# fixture: a new repo with one passing test on the base commit. Prints its path.
fixture() {
  local repo
  repo=$(mktemp -d "$tmp_root/repo.XXXXXX")
  git -C "$repo" init --quiet --initial-branch=develop
  git -C "$repo" config user.email test@example.invalid
  git -C "$repo" config user.name tdd-check-test
  mkdir -p "$repo/src" "$repo/libs" "$repo/tests"
  cat > "$repo/run-tests.sh" <<'EOF'
#!/usr/bin/env bash
# --list-tests stands in for `dotnet test --list-tests` (#46): the names after the line dotnet prints, one
# per test case NUnit would discover. A [Test] or [Theory] is one case, and so is each [TestCase] line and
# each TestCaseData entry of a [TestCaseSource] (the source is the array under test in these fixtures).
if [ "${1:-}" = --list-tests ]; then
  echo 'The following Tests are available:'
  for file in tests/*.cs; do
    while IFS= read -r line; do
      case "$line" in
        *"[Test]"*|*"[Theory]"*) echo "    $file: test" ;;
        *"[TestCase("*|*"new TestCaseData("* ) echo "    $file: case" ;;
      esac
    done < <(grep -Ev '^[[:space:]]*//' "$file")
  done
  exit 0
fi
status=0
while read -r word; do
  grep -rqF "$word" src/ libs/ 2>/dev/null || { echo "red: $word"; status=1; }
done < <(grep -rhoE '// needs: [A-Za-z]+' tests/ | sed 's|// needs: ||')
exit "$status"
EOF
  cat > "$repo/src/Calculator.cs" <<'EOF'
public static class Calculator { public static int Add(int a, int b) => a + b; }
EOF
  cat > "$repo/tests/CalculatorTests.cs" <<'EOF'
public class CalculatorTests
{
    [Test] // needs: Add
    public void Add_TwoNumbers_ReturnsSum() { }

    [TestCase(1, 2)]
    [TestCase(2, 3)]
    public void Add_Cases_ReturnSum(int a, int b) { }
}
EOF
  echo 'public static class Clock { public static int Ticks() => 1; }' > "$repo/libs/Clock.cs"
  # A LIST_CMD that records each call, so a case can tell whether check 3 listed the tests (#1223).
  cat > "$repo/list-marked.sh" <<'EOF'
#!/usr/bin/env bash
[ -z "${LIST_MARKER:-}" ] || echo listed >> "$LIST_MARKER"
exec bash run-tests.sh --list-tests "$@"
EOF
  commit "$repo" "base"
  echo "$repo"
}

commit() { git -C "$1" add -A && git -C "$1" commit --quiet -m "$2"; }

# expect_tdd <description> <pass|fail> <repo> [text the output must contain] [labels] [production dirs, default src/]
expect_tdd() {
  local out status
  out=$(cd "$3" && BASE_SHA=$(git rev-parse HEAD^) TEST_CMD="bash run-tests.sh" PR_LABELS="${5:-}" SRC_DIR="${6:-src/}" "$check" 2>&1)
  status=$?
  if [ "$2" = pass ] && [ "$status" -eq 0 ]; then
    pass "$1"
  elif [ "$2" = fail ] && [ "$status" -ne 0 ] && grep -qF -- "${4:-}" <<<"$out"; then
    pass "$1"
  else
    fail "$1: expected $2${4:+ with '$4'}, got exit $status"
    echo "$out" | sed 's/^/      /'
  fi
}

# A feature PR: a new test that is red on base, and the code that makes it green.
feature_pr() {
  local repo; repo=$(fixture)
  cat >> "$repo/tests/CalculatorTests.cs" <<'EOF'
public class SubtractTests
{
    [Test] // needs: Subtract
    public void Subtract_TwoNumbers_ReturnsDifference() { }
}
EOF
  echo 'public static class Subtractor { public static int Subtract(int a, int b) => a - b; }' > "$repo/src/Subtractor.cs"
  commit "$repo" "feature"
  echo "$repo"
}

# A refactor PR: production code moved and reshaped, behaviour and tests unchanged.
refactor_pr() {
  local repo; repo=$(fixture)
  mkdir -p "$repo/src/Arithmetic"
  git -C "$repo" mv src/Calculator.cs src/Arithmetic/Calculator.cs
  cat > "$repo/src/Arithmetic/Calculator.cs" <<'EOF'
public static class Calculator
{
    public static int Add(int a, int b) => a + b;
}
EOF
  commit "$repo" "refactor"
  echo "$repo"
}

# 1. Feature PRs
expect_tdd "feature PR passes" pass "$(feature_pr)"
expect_tdd "feature PR with a refactor label is still checked as a refactor" fail "$(feature_pr)" "changes files under tests/" refactor

# 1b. libs/ is production code (issue #379): the workflow's SRC_DIR lists src/ and libs/ together.
prod_dirs="src/ libs/"
repo=$(fixture)
echo 'public static class Clock { public static int Ticks() => 2; }' > "$repo/libs/Clock.cs"
commit "$repo" "change libs without a test"
expect_tdd "a libs/ change without a test fails check 1" fail "$repo" "no test under tests/ was added or changed" "" "$prod_dirs"

# The tests depend on the libs/ change; src/ only has the wiring that uses it.
repo=$(fixture)
echo 'public static class Stopwatch { public static int Lap() => 3; }' > "$repo/libs/Stopwatch.cs"
echo 'public static class Program { public static int Lap() => Stopwatch.Lap(); }' > "$repo/src/Program.cs"
cat >> "$repo/tests/CalculatorTests.cs" <<'EOF'
public class StopwatchTests
{
    [Test] // needs: Stopwatch
    public void Lap_ReturnsThree() { }
}
EOF
commit "$repo" "libs change, src wiring, and a test that depends on libs"
expect_tdd "libs/ and src/ wiring with tests that depend on libs/ passes check 4" pass "$repo" "" "" "$prod_dirs"
expect_tdd "the same PR fails when only src/ counts as production (the #98 case)" fail "$repo" "also pass without the production change"

# A test that depends on neither directory's change is red on nothing: both are reset together.
repo=$(fixture)
echo 'public static class Clock { public static int Ticks() => 2; }' > "$repo/libs/Clock.cs"
echo '// a test that passes on base' >> "$repo/tests/CalculatorTests.cs"
commit "$repo" "libs change with a test that doesn't depend on it"
expect_tdd "a libs/ change whose tests also pass on base fails check 4" fail "$repo" "also pass without the production change" "" "$prod_dirs"

# 1c. .razor markup under src/ is production code (#1276): a markup change needs a test, like a .cs change.
repo=$(fixture)
echo '<p>Hej</p>' > "$repo/src/Greeting.razor"
commit "$repo" "change markup without a test"
expect_tdd "a .razor change without a test fails check 1 (#1276)" fail "$repo" "no test under tests/ was added or changed"
repo=$(fixture)
echo '<p>Hej</p>' > "$repo/src/Greeting.razor"
cat >> "$repo/tests/CalculatorTests.cs" <<'EOF2'
public class GreetingTests
{
    [Test] // needs: Hej
    public void Greeting_ShowsHej() { }
}
EOF2
commit "$repo" "markup with its test"
expect_tdd "a .razor change with a test that is red on base passes (#1276)" pass "$repo"

# 2. Refactor PRs (METHODOLOGY section 8)
expect_tdd "refactor PR with the refactor label passes" pass "$(refactor_pr)" "" refactor
expect_tdd "refactor label among other labels passes" pass "$(refactor_pr)" "" "setup,refactor"
expect_tdd "refactor PR without the label fails" fail "$(refactor_pr)" "no test under tests/ was added or changed"

repo=$(refactor_pr)
echo "// a note" >> "$repo/tests/CalculatorTests.cs"
commit "$repo" "touch a test"
expect_tdd "refactor PR that changes a test fails" fail "$repo" "changes files under tests/" refactor

# A refactor that breaks behaviour: tests unchanged, but the suite goes red.
repo=$(fixture)
echo 'public static class Calculator { public static int Sum(int a, int b) => a + b; }' > "$repo/src/Calculator.cs"
commit "$repo" "refactor that breaks the suite"
expect_tdd "refactor PR with a red suite fails" fail "$repo" "the tests fail" refactor

# edit <file> <sed script>: in-place edit that works with GNU and BSD sed (macOS, #87).
# GNU and BSD disagree on "sed -i" and on "\n" in a replacement; a backslash-newline works in both.
edit() {
  sed "$2" "$1" >"$1.tmp" && mv "$1.tmp" "$1"
}

# 3. Skipped tests
for marker in '[Ignore("later")]' '[TestCase(3, 4, IgnoreReason = "later")]' '[Explicit]'; do
  repo=$(feature_pr)
  edit "$repo/tests/CalculatorTests.cs" "s|    \[Test\] // needs: Subtract|    $marker\\
    [Test] // needs: Subtract|"
  git -C "$repo" add -A && git -C "$repo" commit --quiet --amend --no-edit
  expect_tdd "added $marker fails" fail "$repo" "adds skipped tests"
done

repo=$(feature_pr)
edit "$repo/tests/CalculatorTests.cs" 's|Subtract_TwoNumbers_ReturnsDifference() { }|Subtract_TwoNumbers_ReturnsDifference() { Assume.That(false); }|'
git -C "$repo" add -A && git -C "$repo" commit --quiet --amend --no-edit
expect_tdd "added Assume.That fails" fail "$repo" "adds skipped tests"

# 3b. A skip marker inside a string literal is test data, not a skipped test (issue #380).
repo=$(feature_pr)
cat >> "$repo/tests/CalculatorTests.cs" <<'EOF2'
public class MarkerDataTests
{
    [TestCase("Assert.Ignore(\"x\");")]
    public void Marker_InString_IsData(string source) { }
}
EOF2
git -C "$repo" add -A && git -C "$repo" commit --quiet --amend --no-edit
expect_tdd "added [TestCase(\"Assert.Ignore(...)\")] passes" pass "$repo"

repo=$(feature_pr)
edit "$repo/tests/CalculatorTests.cs" 's|Subtract_TwoNumbers_ReturnsDifference() { }|Subtract_TwoNumbers_ReturnsDifference() { Assert.Ignore("x"); }|'
git -C "$repo" add -A && git -C "$repo" commit --quiet --amend --no-edit
expect_tdd "added Assert.Ignore(\"x\"); statement fails" fail "$repo" "adds skipped tests"

repo=$(feature_pr)
edit "$repo/tests/CalculatorTests.cs" "s|    \[Test\] // needs: Subtract|    [Ignore(\"x\")]\\
    [Test] // needs: Subtract|"
git -C "$repo" add -A && git -C "$repo" commit --quiet --amend --no-edit
expect_tdd "added [Ignore(\"x\")] attribute fails" fail "$repo" "adds skipped tests"

# 4. Removed tests
repo=$(fixture)
edit "$repo/tests/CalculatorTests.cs" '/\[TestCase(2, 3)\]/d'
commit "$repo" "delete a test case"
expect_tdd "deleted test fails" fail "$repo" "removes tests"

repo=$(fixture)
edit "$repo/tests/CalculatorTests.cs" 's|    \[Test\] // needs: Add|    // [Test] // needs: Add|'
commit "$repo" "comment out a test"
expect_tdd "commented-out [Test] fails" fail "$repo" "removes tests"

# 4e. The count comes from the test run, not from the attributes (#46). Merging several [TestCase] lines into
# one [TestCaseSource] with the same cases keeps the count, so check 3 passes; the attribute count drops from
# three to one, which is what the old regex got wrong.
repo=$(fixture)
cat > "$repo/tests/CalculatorTests.cs" <<'EOF'
public class CalculatorTests
{
    [Test] // needs: Add
    public void Add_TwoNumbers_ReturnsSum() { }

    [TestCase(1, 2)]
    [TestCase(2, 3)]
    [TestCase(3, 4)]
    public void Add_Cases_ReturnSum(int a, int b) { }
}
EOF
commit "$repo" "three test cases"
cat > "$repo/tests/CalculatorTests.cs" <<'EOF'
public class CalculatorTests
{
    [Test] // needs: Add
    public void Add_TwoNumbers_ReturnsSum() { }

    private static readonly object[] SumCases =
    {
        new TestCaseData(1, 2),
        new TestCaseData(2, 3),
        new TestCaseData(3, 4),
    };

    [TestCaseSource(nameof(SumCases))]
    public void Add_Cases_ReturnSum(int a, int b) { }
}
EOF
commit "$repo" "merge the cases into one TestCaseSource"
expect_tdd "a [TestCase] to [TestCaseSource] cleanup passes check 3" pass "$repo"

# The same list still catches a case really deleted from the source.
repo=$(fixture)
cat > "$repo/tests/CalculatorTests.cs" <<'EOF'
public class CalculatorTests
{
    [Test] // needs: Add
    public void Add_TwoNumbers_ReturnsSum() { }

    private static readonly object[] SumCases =
    {
        new TestCaseData(1, 2),
        new TestCaseData(2, 3),
        new TestCaseData(3, 4),
    };

    [TestCaseSource(nameof(SumCases))]
    public void Add_Cases_ReturnSum(int a, int b) { }
}
EOF
commit "$repo" "three cases from a source"
edit "$repo/tests/CalculatorTests.cs" '/new TestCaseData(3, 4),/d'
commit "$repo" "delete a case from the source"
expect_tdd "deleting a case from a TestCaseSource still fails check 3" fail "$repo" "removes tests"

# 4b. The run without the change fails before any test runs (issue #49).
# pr_with_runner <repo> <error line>: a feature PR whose test runner prints <error line> and exits 1
# when src/Project.marker is missing, the way `dotnet test` stops when it finds no project to build.
pr_with_runner() {
  local repo=$1 runner
  runner=$(cat "$repo/run-tests.sh")
  {
    echo '#!/usr/bin/env bash'
    echo "[ -f src/Project.marker ] || { echo '$2'; exit 1; }"
    tail -n +2 <<<"$runner"
  } > "$repo/run-tests.sh"
  touch "$repo/src/Project.marker"
  git -C "$repo" add -A && git -C "$repo" commit --quiet --amend --no-edit
}

for error in 'MSBUILD : error MSB1003: Specify a project or solution file.' \
             'MSBUILD : error MSB1009: Project file does not exist.' \
             '/repo/Test.csproj : error NU1101: Unable to find package NUnit.'; do
  repo=$(feature_pr)
  pr_with_runner "$repo" "$error"
  expect_tdd "setup failure on base is not red: ${error#*error }" fail "$repo" "failed before any test ran"
done

# A compile error caused by the missing production code is still red.
repo=$(feature_pr)
runner=$(cat "$repo/run-tests.sh")
echo "${runner//echo \"red: \$word\"/echo \"Calc.cs(1,1): error CS0103: The name '\$word' does not exist\"}" > "$repo/run-tests.sh"
git -C "$repo" add -A && git -C "$repo" commit --quiet --amend --no-edit
expect_tdd "compile error from missing production code is red" pass "$repo"

# 4c. Annotations (issue #133). setup-dotnet's csc problem matcher turns a line like
# "File.cs(1,1): error CS0103: ..." into an ##[error] annotation. The base run is expected to fail to
# compile, so its output must not match, and the real failure goes to the summary. The head is never run here
# (#1225): its compile errors are the required `test` job's annotations.
csc_line='^[^[:space:]].*\([0-9]+(,[0-9]+)*\): +(error|warning) +[A-Za-z]+[0-9]+:'
run_check() { # run_check <repo> [summary file]: the check's output in $out
  out=$(cd "$1" && BASE_SHA=$(git rev-parse HEAD^) TEST_CMD="bash run-tests.sh" GITHUB_STEP_SUMMARY="${2:-}" "$check" 2>&1)
}
annotation() { # annotation <description> <command...>
  if "${@:2}"; then echo "PASS  $1"; else echo "FAIL  $1"; echo "$out" | sed 's/^/      /'; failures=$((failures + 1)); fi
}
compile_error_runner() { # the fixture's runner, printing a compiler error for each missing word
  local runner; runner=$(cat "$1/run-tests.sh")
  echo "${runner//echo \"red: \$word\"/echo \"Calc.cs(1,1): error CS0103: The name '\$word' does not exist [/repo/Calc.csproj]\"}" > "$1/run-tests.sh"
}

repo=$(feature_pr)
compile_error_runner "$repo"
git -C "$repo" add -A && git -C "$repo" commit --quiet --amend --no-edit
run_check "$repo"
annotation "expected compile errors of the base run are not annotations" bash -c '! grep -qE "$1" <<<"$2"' _ "$csc_line" "$out"
annotation "the base run's output is still in the log" grep -qF "| Calc.cs(1,1): error CS0103: The name" <<<"$out"

repo=$(feature_pr)
compile_error_runner "$repo"
echo 'public static class Subtract { }' > "$repo/libs/Subtract.cs" # a library already has the word, so base is green
git -C "$repo" add -A && git -C "$repo" commit --quiet --amend --no-edit
summary="$tmp_root/summary.md"
run_check "$repo" "$summary"
annotation "the real failure goes to the job summary" grep -qF "the PR's tests also pass without the production change" "$summary"

# 4d. Label events (issue #136). A label other than "refactor" doesn't change what tdd-check checks, so the
# check reports the last completed tdd-check result on the PR's head commit again, read with `gh api`, and
# doesn't run the suite. Without such a result, or while another tdd-check run is still going, it runs in full.
stub_bin="$tmp_root/stub-bin"
mkdir -p "$stub_bin"
printf '%s\n' '#!/usr/bin/env bash' 'printf "%s\n" "$STUB_CHECK_RUNS"' > "$stub_bin/gh"
chmod +x "$stub_bin/gh"
runs() { # runs <status:conclusion>...: a check-runs answer, oldest first, with this run itself last (in progress)
  local items="" n=0 pair
  for pair in "$@" "in_progress:"; do
    n=$((n + 1))
    items+="${items:+,}{\"name\":\"tdd-check\",\"status\":\"${pair%%:*}\",\"conclusion\":\"${pair#*:}\",\"completed_at\":\"2026-11-24T10:0$n:00Z\"}"
  done
  echo "{\"check_runs\":[$items]}"
}
label_event() { # label_event <description> <pass|fail> <repo> <action> <label> <check runs> <text the output must contain>
  local out status
  out=$(cd "$3" && rm -f suite-ran && BASE_SHA=$(git rev-parse HEAD^) TEST_CMD="bash run-tests-marked.sh" \
    LIST_CMD="bash run-tests.sh --list-tests" \
    EVENT_ACTION="$4" EVENT_LABEL="$5" PR_HEAD_SHA=abc123 GITHUB_REPOSITORY=example/repo STUB_CHECK_RUNS="$6" \
    PATH="$stub_bin:$PATH" "$check" 2>&1)
  status=$?
  if { [ "$2" = pass ] && [ "$status" -eq 0 ]; } || { [ "$2" = fail ] && [ "$status" -ne 0 ]; }; then
    if grep -qF -- "$7" <<<"$out"; then echo "PASS  $1"; return; fi
  fi
  echo "FAIL  $1: expected $2 with '$7', got exit $status"
  echo "$out" | sed 's/^/      /'
  failures=$((failures + 1))
}
marked() { # marked <repo>: the fixture's runner also leaves suite-ran behind, so a case can tell whether the suite ran
  # An absolute path: the suite runs only in the base copy, a worktree elsewhere (#1225).
  printf '%s\n' "touch '$1/suite-ran'" 'exec bash run-tests.sh "$@"' > "$1/run-tests-marked.sh"
  git -C "$1" add -A && git -C "$1" commit --quiet --amend --no-edit
  echo "$1"
}
ran() { if [ -f "$2/suite-ran" ]; then echo "PASS  $1"; else echo "FAIL  $1: the suite didn't run (no $2/suite-ran)"; failures=$((failures + 1)); fi; }
not_ran() { if [ -f "$2/suite-ran" ]; then echo "FAIL  $1: the suite ran ($2/suite-ran exists)"; failures=$((failures + 1)); else echo "PASS  $1"; fi; }

# The check reads the earlier runs with jq; without jq it finds none and runs in full, so these cases need jq (#949).
# On a laptop without it they skip with one line; in CI (CI=true) a missing jq fails, so they can't pass untested.
if ! command -v jq >/dev/null 2>&1; then
  if [ "${CI:-}" = true ]; then
    echo "FAIL  the label-event cases need jq, which isn't installed"
    failures=$((failures + 1))
  else
    echo "SKIP: the label-event cases need jq, which isn't installed (on Windows: winget install jqlang.jq)"
  fi
else
  # A refactor PR without the label fails a full run, so a pass here can only be the reused result.
  repo=$(marked "$(refactor_pr)")
  label_event "a label event reports an earlier success again" pass "$repo" labeled documentation "$(runs completed:success)" "reports the last tdd-check result on this commit again"
  not_ran "a reused success doesn't run the suite" "$repo"

  repo=$(marked "$(feature_pr)")
  label_event "a label event reports an earlier failure again" fail "$repo" unlabeled documentation "$(runs completed:success completed:failure)" "the last tdd-check run on this commit failed"
  not_ran "a reused failure doesn't run the suite" "$repo"

  repo=$(marked "$(feature_pr)")
  label_event "a cancelled run isn't a result to report" pass "$repo" labeled documentation "$(runs completed:cancelled)" "no earlier tdd-check result on this commit"
  ran "without an earlier result the suite runs" "$repo"

  repo=$(marked "$(feature_pr)")
  label_event "another run still going means a full run" pass "$repo" labeled documentation "$(runs completed:failure in_progress:)" "another tdd-check run on this commit is still going"
  ran "while another run is going the suite runs" "$repo"

  repo=$(marked "$(refactor_pr)")
  label_event "the refactor label still runs in full" fail "$repo" labeled refactor "$(runs completed:success)" "no test under tests/ was added or changed"
  ran "the refactor label runs the suite" "$repo"
fi

# 4a. Comment-only changes under src/ (issue #361): checks 1 and 4 skip them, a code change still gets them.
comment_pr() { # comment_pr <lines to add above the code line in src/Calculator.cs> [replacement for the code line]
  local repo; repo=$(fixture)
  { printf '%b\n' "$1"; echo "${2:-public static class Calculator { public static int Add(int a, int b) => a + b; }}"; } > "$repo/src/Calculator.cs"
  commit "$repo" "comment"
  echo "$repo"
}
removed_comment_pr() {
  local repo; repo=$(fixture)
  echo '// old note' > "$repo/src/Note.cs"; commit "$repo" "note"
  echo '' > "$repo/src/Note.cs"; commit "$repo" "drop the note"
  echo "$repo"
}
changed_code='public static class Calculator { public static int Add(int a, int b) => b + a; }'
expect_tdd "a // comment added under src/ passes without a test" pass "$(comment_pr '// Stryker disable once Boolean')"
expect_tdd "///, /* */ and blank lines added under src/ pass" pass "$(comment_pr '/// <summary>x</summary>\n\n/* note\n * more\n */')"
expect_tdd "a removed comment line passes" pass "$(removed_comment_pr)"
expect_tdd "a comment next to a code change still needs a test" fail "$(comment_pr '// Stryker disable once Boolean' "$changed_code")" "no test under tests/ was added or changed"
repo=$(comment_pr '// Stryker disable once Boolean' "$changed_code")
echo '// a note' >> "$repo/tests/CalculatorTests.cs"
git -C "$repo" add -A && git -C "$repo" commit --quiet --amend --no-edit
expect_tdd "a comment next to a code change still needs red on base" fail "$repo" "also pass without the production change"
expect_tdd "a #pragma line is not a comment" fail "$(comment_pr '#pragma warning disable CS1591')" "no test under tests/ was added or changed"
expect_tdd "a trailing // comment after code is a code change" fail "$(comment_pr '' 'public static class Calculator { public static int Add(int a, int b) => a + b; } // x')" "no test under tests/ was added or changed"
# A comment-looking diff line that is code (review of #401). Each is red against the line-by-line pattern.
operand_pr() { # a base file with a wrapped operator line, and the PR changing only that line
  local repo; repo=$(fixture)
  printf 'public static class Calculator { public static int Add(int a, int b) =>\n    a\n    * rate; }\n' > "$repo/src/Calculator.cs"; commit "$repo" "wrapped"
  sed 's/\* rate;/* discountRate;/' "$repo/src/Calculator.cs" > "$repo/src/Calculator.tmp" && mv "$repo/src/Calculator.tmp" "$repo/src/Calculator.cs"; commit "$repo" "change operand"
  echo "$repo"
}
expect_tdd "a changed wrapped '* operand;' line is code" fail "$(operand_pr)" "no test under tests/ was added or changed"
expect_tdd "code after a one-line block comment is code" fail "$(comment_pr '/* x */ return 1;')" "no test under tests/ was added or changed"
expect_tdd "code after a closing */ is code" fail "$(comment_pr '/* x\n*/ return 1;')" "no test under tests/ was added or changed"
expect_tdd "an unindented ++x; line is code" fail "$(comment_pr '++x;')" "no test under tests/ was added or changed"
expect_tdd "a // inside a string is not a comment" fail "$(comment_pr 'var u = "http://x";')" "no test under tests/ was added or changed"
# A multi-line string (#484): a line inside it that starts with // is string content, not a comment.
string_pr() { # string_pr <opening of the string> <closing>: a base file with a multi-line string, the PR changing a //-line inside it
  local repo; repo=$(fixture)
  printf 'public static class Calculator { public static string Text() => %s\n// old\n%s; }\n' "$1" "$2" > "$repo/src/Calculator.cs"; commit "$repo" "string"
  sed 's|^// old$|// new|' "$repo/src/Calculator.cs" > "$repo/src/Calculator.tmp" && mv "$repo/src/Calculator.tmp" "$repo/src/Calculator.cs"; commit "$repo" "change the string"
  echo "$repo"
}
expect_tdd "a changed // line inside a raw string is a code change" fail "$(string_pr '"""' '"""')" "no test under tests/ was added or changed"
expect_tdd "a changed // line inside a verbatim string is a code change" fail "$(string_pr '@"' '"')" "no test under tests/ was added or changed"
expect_tdd "a changed // line inside an interpolated verbatim string is a code change" fail "$(string_pr '@$"' '"')" "no test under tests/ was added or changed"
libs_comment_pr() { # a comment added to libs/Clock.cs, which is production code since #379
  local repo; repo=$(fixture)
  { echo '// Stryker disable once Boolean'; cat "$repo/libs/Clock.cs"; } > "$repo/libs/Clock.tmp" && mv "$repo/libs/Clock.tmp" "$repo/libs/Clock.cs"; commit "$repo" "comment"
  echo "$repo"
}
expect_tdd "a // comment added under libs/ passes without a test" pass "$(libs_comment_pr)" "" "" "src/ libs/"

# 3b. A list run that loses part of a project's cases is not a removed test (#923). The runner lists each test
# file as a project. `--list-tests <dll>` lists that one project, the way `dotnet test <dll> --list-tests` does.
# `--list-tests` alone lists them all the way a solution run does in CI: projects in parallel, so the
# "Test run for <path>/<Project>.dll" lines are not next to their cases (the PR side prints every header first,
# the base every case first; seen on #928). <drop> is a shell condition: when it holds, CalculatorTests lists no
# case. <hide header> is one too: when it holds, the whole list run leaves out CalculatorTests' "Test run for"
# line but still lists its cases, the way one project's header went missing in #1207. <fail listing> is one
# too: when it holds, listing CalculatorTests on its own fails, the way a lost list run can produce no list.
# A full list run also creates tests/bin/<Project>.dll for each test file present, the way the build does, so
# a project the PR added or removed has no DLL on that side. Every list run is counted in $lists
# (<repo>.lists); the PR side is listed first, then the base.
# project_pr <drop> [PR change] [hide header] [fail listing]: the base gets the runner and a second project
# (ClockTests), the PR adds pr.marker and runs <PR change> (default: tests_note).
# tests_note changes tests/ClockTests.cs, so the PR touches TEST_DIR and check 3 lists the tests (#1223).
tests_note='echo "// a note" >> "$repo/tests/ClockTests.cs"'
project_pr() {
  local repo runner hide=${3:-false} fail_listing=${4:-false}; repo=$(fixture)
  runner=$(tail -n +2 "$repo/run-tests.sh")
  { echo '#!/usr/bin/env bash'
    cat <<RUNNER
cases_of() { # cases_of <project>
  if [ "\$1" = CalculatorTests ] && { $1; }; then return; fi
  grep -Ev '^[[:space:]]*//' "tests/\$1.cs" | while IFS= read -r line; do
    case "\$line" in
      *"[Test]"*|*"[Theory]"*) echo "    \$1: test" ;;
      *"[TestCase("*|*"new TestCaseData("*) echo "    \$1: case" ;;
    esac
  done
}
header() { echo "Test run for \$PWD/tests/bin/\$1.dll (.NETCoreApp,Version=v10.0)"; }
if [ "\${1:-}" = --list-tests ]; then
  lists="$repo.lists"
  echo \$((\$(cat "\$lists" 2>/dev/null || echo 0) + 1)) > "\$lists"
  dll=\$(printf '%s\\n' "\$@" | grep '\\.dll\$')
  if [ -n "\$dll" ]; then
    project=\$(basename "\$dll" .dll)
    if [ "\$project" = CalculatorTests ] && { $fail_listing; }; then
      echo "error: the tests of \$project could not be listed" >&2; exit 1
    fi
    header "\$project"; echo 'The following Tests are available:'; cases_of "\$project"
    exit 0
  fi
  mkdir -p tests/bin
  for file in tests/*.cs; do : > "tests/bin/\$(basename "\$file" .cs).dll"; done
  projects=\$(for file in tests/*.cs; do basename "\$file" .cs; done)
  if [ -f pr.marker ]; then
    for p in \$projects; do if [ "\$p" = CalculatorTests ] && { $hide; }; then continue; fi; header "\$p"; done
    echo 'The following Tests are available:'
    for p in \$projects; do cases_of "\$p"; done
  else
    echo 'The following Tests are available:'
    for p in \$projects; do cases_of "\$p"; done
    for p in \$projects; do if [ "\$p" = CalculatorTests ] && { $hide; }; then continue; fi; header "\$p"; done
  fi
  exit 0
fi
RUNNER
    echo "$runner"
  } > "$repo/run-tests.sh"
  printf 'public class ClockTests\n{\n    [Test]\n    public void Ticks_IsOne() { }\n}\n' > "$repo/tests/ClockTests.cs"
  commit "$repo" "runner with projects"
  touch "$repo/pr.marker"
  eval "${2:-$tests_note}"
  commit "$repo" "pr"
  echo "$repo"
}
expect_tdd "interleaved list output of parallel projects passes a PR that removes no test" pass "$(project_pr false)"
expect_tdd "a project that lists no cases in the PR is an incomplete list, not a removed test" \
  fail "$(project_pr '[ -f pr.marker ]')" "the test list is incomplete"
expect_tdd "the incomplete list names the project" \
  fail "$(project_pr '[ -f pr.marker ]')" "CalculatorTests listed 3 cases on base and 0 in the PR"
expect_tdd "a short base list run that is full per project passes" pass "$(project_pr '[ ! -f pr.marker ] && [ "$(cat "$lists")" -le 2 ]')"
expect_tdd "a short base list run doesn't hide a test the PR removes (#948)" \
  fail "$(project_pr '[ ! -f pr.marker ] && [ "$(cat "$lists")" -le 2 ]' 'edit "$repo/tests/CalculatorTests.cs" "/TestCase(2, 3)/d"')" \
  "the PR removes tests (4 on base, 3 in the PR)"
expect_tdd "a project with no cases on base and some in the PR is an incomplete list (#948)" \
  fail "$(project_pr '[ ! -f pr.marker ]')" "CalculatorTests listed 0 cases on base and 3 in the PR"
expect_tdd "a short first list run that is full the second time passes" pass "$(project_pr '[ -f pr.marker ] && [ "$(cat "$lists")" -le 1 ]')"
expect_tdd "a case deleted from a project that still lists cases removes tests" \
  fail "$(project_pr false 'edit "$repo/tests/CalculatorTests.cs" "/TestCase(2, 3)/d"')" "the PR removes tests (4 on base, 3 in the PR)"
expect_tdd "a deleted test project removes tests" \
  fail "$(project_pr false 'git -C "$repo" rm --quiet tests/ClockTests.cs')" "the PR removes tests (4 on base, 3 in the PR)"

# 3c. A list run that loses a project's "Test run for" line (#1207): the full list still counts the project's
# cases, but project_dlls never names it, so it used to be missing from that side's per-project sum and looked
# like removed tests. Each side now also lists the projects the other side's list names, so its cases are
# counted where its header was lost.
expect_tdd "a project whose header the PR's list run lost is not a removed test (#1207)" \
  pass "$(project_pr false "$tests_note" '[ -f pr.marker ]')"
expect_tdd "a project whose header the base's list run lost is not a removed test (#1207)" \
  pass "$(project_pr false "$tests_note" '[ ! -f pr.marker ]')"
# When the per-project sums differ, both sides' counts are printed, so the log shows which project is missing.
repo=$(project_pr false 'edit "$repo/tests/CalculatorTests.cs" "/TestCase(2, 3)/d"')
expect_tdd "differing per-project sums print the base's counts (#1207)" fail "$repo" "  CalculatorTests 3"
expect_tdd "differing per-project sums print the PR's counts (#1207)" fail "$repo" "  CalculatorTests 2"
# A project that neither list names is caught by the per-project sum against each side's own full list.
expect_tdd "a project both list runs lost their header for is an incomplete list (#1207)" \
  fail "$(project_pr false "$tests_note" 'true')" "the test list is incomplete"
# A project that only the other side's list names is skipped only when its DLL is missing on this side, which
# means the PR added or removed the project. When the DLL exists, a listing error fails the count, and a
# project that lists no case is recorded as 0 so it fails as an incomplete list rather than vanishing (#1207).
expect_tdd "a project that only the other side names and cannot be listed is not skipped (#1207)" \
  fail "$(project_pr '[ ! -f pr.marker ]' "$tests_note" '[ ! -f pr.marker ]' '[ ! -f pr.marker ]')" \
  "could not be listed on its own"
expect_tdd "a project that only the other side names and lists no case is an incomplete list (#1207)" \
  fail "$(project_pr '[ ! -f pr.marker ]' "$tests_note" '[ ! -f pr.marker ]')" \
  "CalculatorTests listed 0 cases on base and 3 in the PR"

# 4d. The red-on-base worktree is removed on exit and on interrupt (#479).
# interrupted_pr <repo>: the runner stops the check itself (SIGTERM) once it runs in the base copy (no src/Subtractor.cs).
worktrees_left() { git -C "$1" worktree list | wc -l; }
repo=$(feature_pr)
runner=$(cat "$repo/run-tests.sh")
{ echo '#!/usr/bin/env bash'; echo '[ -f src/Subtractor.cs ] || kill -TERM "$(cat '"$repo".pid')"'; tail -n +2 <<<"$runner"; } > "$repo/run-tests.sh"
git -C "$repo" add -A && git -C "$repo" commit --quiet --amend --no-edit
(cd "$repo" && BASE_SHA=$(git rev-parse HEAD^) TEST_CMD="bash run-tests.sh" bash -c 'echo $$ > "$0"; exec "$1"' "$repo.pid" "$check" >/dev/null 2>&1)
if [ "$(worktrees_left "$repo")" -eq 1 ]; then echo "PASS  an interrupted check leaves no worktree"; else echo "FAIL  an interrupted check leaves no worktree"; git -C "$repo" worktree list | sed 's/^/      /'; failures=$((failures + 1)); fi
repo=$(feature_pr)
expect_tdd "a finished check leaves no worktree" pass "$repo"
if [ "$(worktrees_left "$repo")" -eq 1 ]; then echo "PASS  a finished check leaves no worktree (list)"; else echo "FAIL  a finished check leaves no worktree (list)"; git -C "$repo" worktree list | sed 's/^/      /'; failures=$((failures + 1)); fi

# 4f. Check 3 (no test removed) lists the tests only when the PR changes a file under TEST_DIR (#1223): a test
# case can only be removed through a file under TEST_DIR, so every other PR skips both list runs.
# expect_tdd_listing <description> <pass|fail> <repo> <ran|not-ran> [text the output must contain]:
# like expect_tdd, with a LIST_CMD that records each call in <repo>.list-ran.
expect_tdd_listing() {
  local out status marker="$3.list-ran" listed=not-ran
  rm -f "$marker"
  out=$(cd "$3" && BASE_SHA=$(git rev-parse HEAD^) TEST_CMD="bash run-tests.sh" LIST_CMD="bash list-marked.sh" \
    LIST_MARKER="$marker" "$check" 2>&1)
  status=$?
  [ ! -f "$marker" ] || listed=ran
  if { [ "$2" = pass ] && [ "$status" -eq 0 ]; } || { [ "$2" = fail ] && [ "$status" -ne 0 ] && grep -qF -- "${5:-}" <<<"$out"; }; then
    if [ "$listed" = "$4" ]; then
      pass "$1"
    else
      fail "$1: expected the listing to be $4, but it was $listed"
    fi
  else
    fail "$1: expected $2${5:+ with '$5'}, got exit $status"
    echo "$out" | sed 's/^/      /'
  fi
}

repo=$(fixture)
echo 'more docs' >> "$repo/README.md"
commit "$repo" "docs only"
expect_tdd_listing "a docs-only PR passes and never lists the tests (#1223)" pass "$repo" not-ran

repo=$(comment_pr '// Stryker disable once Boolean')
expect_tdd_listing "a comment-only production change passes and never lists the tests (#1223)" pass "$repo" not-ran

repo=$(fixture)
echo 'public static class Subtractor { public static int Subtract(int a, int b) => a - b; }' > "$repo/src/Subtractor.cs"
commit "$repo" "production code without a test"
expect_tdd_listing "production code without a test fails check 1 and never lists the tests (#1223)" \
  fail "$repo" not-ran "no test under tests/ was added or changed"

repo=$(fixture)
cat > "$repo/tests/MoreTests.cs" <<'EOF'
public class MoreTests
{
    [Test]
    public void More() { }
}
EOF
commit "$repo" "add a test file"
expect_tdd_listing "an added test file still lists the tests (#1223)" pass "$repo" ran

repo=$(fixture)
echo '// a note' >> "$repo/tests/CalculatorTests.cs"
commit "$repo" "modify a test file"
expect_tdd_listing "a modified test file still lists the tests (#1223)" pass "$repo" ran

repo=$(fixture)
git -C "$repo" rm --quiet tests/CalculatorTests.cs
commit "$repo" "delete the test file"
expect_tdd_listing "a deleted test file still lists the tests and fails check 3 (#1223)" fail "$repo" ran "removes tests"

repo=$(fixture)
git -C "$repo" mv tests/CalculatorTests.cs tests/CalcTests.cs
commit "$repo" "move the test file"
expect_tdd_listing "a moved test file still lists the tests (#1223)" pass "$repo" ran

# The base's list run does not audit packages (#1393): an advisory published after the base was merged fails
# its restore (NU1903 as an error), and the PR that fixes it could then never prove its test count. The PR's own
# list run still audits, as the required restore job does. The fixture's "vulnerable" file stands in for a
# package with an advisory, and list-audited.sh for a restore that audits unless -p:NuGetAudit=false is passed.
audited_fixture() {
  local repo; repo=$(fixture)
  cat > "$repo/list-audited.sh" <<'EOF'
#!/usr/bin/env bash
if [ -f vulnerable ] && [[ " $* " != *" -p:NuGetAudit=false "* ]]; then
  echo "error NU1903: Warning As Error: Package 'Vulnerable' 1.0.0 has a known high severity vulnerability"; exit 1
fi
exec bash run-tests.sh --list-tests "$@"
EOF
  echo "$repo"
}
expect_audited() { # expect_audited <description> <pass|fail> <repo> [text the output must contain]
  local out status
  out=$(cd "$3" && BASE_SHA=$(git rev-parse HEAD^) TEST_CMD="bash run-tests.sh" LIST_CMD="bash list-audited.sh" "$check" 2>&1)
  status=$?
  if { [ "$2" = pass ] && [ "$status" -eq 0 ]; } || { [ "$2" = fail ] && [ "$status" -ne 0 ] && grep -qF -- "${4:-}" <<<"$out"; }; then
    pass "$1"
  else
    fail "$1: expected $2${4:+ with '$4'}, got exit $status"
    echo "$out" | sed 's/^/      /'
  fi
}

repo=$(audited_fixture)
touch "$repo/vulnerable"
commit "$repo" "base with a package an advisory now flags"
git -C "$repo" rm --quiet vulnerable
echo '// a note' >> "$repo/tests/CalculatorTests.cs"
commit "$repo" "pin the package past the advisory"
expect_audited "a PR that fixes a package the base's audit fails on still lists the base's tests (#1393)" pass "$repo"

repo=$(audited_fixture)
commit "$repo" "base"
touch "$repo/vulnerable"
echo '// a note' >> "$repo/tests/CalculatorTests.cs"
commit "$repo" "add a package an advisory flags"
expect_audited "the PR's own list run still audits its packages (#1393)" fail "$repo" "could not be listed in the PR"

# 4g. Check 4 runs the suite only on base (#1225): the required `test` job already proves the head green, so
# tdd-check runs TEST_CMD once, in the base copy, and never in the PR's own checkout.
# head_runs <repo>: how many TEST_CMD runs had the PR's checkout as their directory, and how many in all.
head_runs() {
  local calls="$1.test-runs" status
  rm -f "$calls"
  printf '%s\n' 'pwd -P >> "$TEST_RUNS"' 'exec bash run-tests.sh "$@"' > "$1/run-tests-counted.sh"
  git -C "$1" add -A && git -C "$1" commit --quiet --amend --no-edit
  out=$(cd "$1" && BASE_SHA=$(git rev-parse HEAD^) TEST_CMD="bash run-tests-counted.sh" LIST_CMD="bash run-tests.sh --list-tests" \
    TEST_RUNS="$calls" "$check" 2>&1)
  status=$?
  head_count=$(grep -cxF "$(cd "$1" && pwd -P)" "$calls" 2>/dev/null)
  all_count=$(grep -c . "$calls" 2>/dev/null)
  return "$status"
}
repo=$(feature_pr)
if head_runs "$repo" && [ "${head_count:-0}" -eq 0 ] && [ "${all_count:-0}" -eq 1 ]; then
  pass "a feature PR runs the tests once, on base, never on the head (#1225)"
else
  fail "a feature PR runs the tests once, on base, never on the head (#1225): ${head_count:-0} run(s) on the head, ${all_count:-0} in all"
  echo "$out" | sed 's/^/      /'
fi
# A refactoring PR keeps its own green run: "refactor PR with a red suite fails" (section 2) still holds.

# 5. The workflow (finding 1 and 3)
wf() { grep -qE "$2" "$workflow" && echo "PASS  $1" || { echo "FAIL  $1: '$2' not in $workflow"; failures=$((failures + 1)); }; }
wf "workflow re-runs on label changes" 'types: \[opened, synchronize, reopened, labeled, unlabeled\]'
wf "workflow takes BASE_SHA from the merge commit's first parent" 'BASE_SHA=\$\(git rev-parse HEAD\^1\)'
wf "workflow passes the PR's labels" 'PR_LABELS: \$\{\{ join\(github\.event\.pull_request\.labels\.\*\.name, '"','"'\) \}\}'
wf "workflow treats libs/ as production code (issue #379)" "SRC_DIR: 'src/ libs/'( #.*)?$"
wf "workflow treats .razor under src/ and libs/ as production code (#1276)" "SRC_FILE_REGEX: '[\\][.][(]cs[|]razor[)][\$]'( #.*)?$"
wf "workflow checks tools/Analyzers (issue #49): SRC_DIR" 'SRC_DIR: tools/Analyzers/Team\.Analyzers/$'
wf "workflow checks tools/Analyzers (issue #49): TEST_DIR" 'TEST_DIR: tools/Analyzers/Team\.Analyzers\.Tests/$'
wf "workflow passes the event and its label (issue #136)" 'EVENT_LABEL: \$\{\{ github\.event\.label\.name \}\}'
wf "workflow can read the earlier check runs (issue #136)" 'checks: read'
wf "workflow has a concurrency group per PR (issue #136)" 'group: \$\{\{ github\.workflow \}\}-\$\{\{ github\.event\.pull_request\.number \}\}'
wf "a label run never cancels a run in progress (issue #136)" "cancel-in-progress: \\\$\\{\\{ github\\.event\\.action != 'labeled' && github\\.event\\.action != 'unlabeled' \\}\\}"
api_workflow="$here/../../.github/workflows/api-tests.yml"
if grep -qF "cancel-in-progress: \${{ github.event_name == 'pull_request' }}" "$api_workflow"; then
  echo "PASS  api-tests.yml cancels in-progress runs for pull requests only (issue #136)"
else
  echo "FAIL  api-tests.yml cancels in-progress runs for pull requests only (issue #136)"
  test_report_tail cancel-in-progress "$(grep -F 'cancel-in-progress' "$api_workflow")"
  failures=$((failures + 1))
fi
if grep -qF 'pull_request.base.sha' "$workflow"; then
  echo "FAIL  workflow no longer uses pull_request.base.sha"
  test_report_tail "$(basename "$workflow")" "$(grep -nF 'pull_request.base.sha' "$workflow")"
  failures=$((failures + 1))
else
  echo "PASS  workflow no longer uses pull_request.base.sha"
fi

exit $(( failures > 0 ))
