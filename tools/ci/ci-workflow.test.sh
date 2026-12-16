#!/usr/bin/env bash
# Checks that .github/workflows/ci.yml runs the CI scripts that aren't *.test.sh (issue #54),
# and that it never cancels a push run on develop or main (issue #131).
# Usage: tools/ci/ci-workflow.test.sh   (exit code 0 = every check passes)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

root=$(cd "$(dirname "$0")/../.." && pwd)
ci="$root/.github/workflows/ci.yml"
failures=0

# job_block <job name>: the lines of one job, from "  <name>:" to the next job
job_block() {
  awk -v job="  $1:" '
    $0 == job { inside = 1; print; next }
    inside && /^  [A-Za-z0-9_-]+:/ { exit }
    inside { print }
  ' "$ci"
}

# One compile error fails build only: format and test wait for it and are skipped (issue #134).
# The job names stay the same, so required checks keep working.
for job in build format test; do
  expect "ci.yml has a $job job" test -n "$(job_block "$job")"
done
for job in format test; do
  expect "$job runs only after build" grep -qE '^    needs: (\[?build\]?|\[plan, build\])$' <<<"$(job_block "$job")"
done

# contract compiles the services too: one compile error fails build only (issue #322)
expect "contract runs only after build" grep -qE '^    needs: (\[?build\]?|\[plan, build\])( #.*)?$' <<<"$(job_block contract)"

build_rules=$(job_block build-rules)

expect "ci.yml runs on pull requests" grep -qE '^  pull_request:' "$ci"
# A newer push cancels a PR's run, but never a push run on develop or main (issue #131):
# close merges would cancel each other's runs and leave a merge without a verdict.
expect "ci.yml cancels in-progress runs for pull requests only" \
  grep -qF "cancel-in-progress: \${{ github.event_name == 'pull_request' }}" "$ci"
expect "ci.yml has a build-rules job" test -n "$build_rules"
expect "build-rules runs tools/ci/check-build-rules.sh" \
  grep -qE 'run: (tools/ci/summarize\.sh .* -- )?tools/ci/check-build-rules\.sh$' <<<"$build_rules"
expect "build-rules sets up the SDK pinned in global.json" \
  grep -qE 'global-json-file: global\.json' <<<"$build_rules"
expect "build-rules has no continue-on-error" \
  bash -c '! grep -q "continue-on-error" <<<"$1"' _ "$build_rules"

stack_check=$(job_block stack-check)

expect "ci.yml has a stack-check job" test -n "$stack_check"
expect "stack-check runs tools/ci/stack-check.sh" \
  grep -qE 'run: (tools/ci/summarize\.sh .* -- )?tools/ci/stack-check\.sh$' <<<"$stack_check"
expect "stack-check runs on pull requests only" \
  grep -qF "if: github.event_name == 'pull_request'" <<<"$stack_check"
expect "stack-check checks out the full history" \
  grep -qE 'fetch-depth: 0' <<<"$stack_check"
expect "stack-check can read pull requests" \
  grep -qE 'pull-requests: read' <<<"$stack_check"
expect "stack-check cannot write anything" \
  bash -c '! grep -qE "(contents|issues|pull-requests): write" <<<"$1"' _ "$stack_check"

# Folded jobs (issue #606, step 1): fewer small jobs per push. The old jobs stay until the owner swaps the required
# checks in the rulesets (step 2); a later PR removes them (step 3).
# timeout_of <job>: the job's timeout-minutes
timeout_of() { sed -n 's/^    timeout-minutes: \([0-9][0-9]*\)\( #.*\)\{0,1\}$/\1/p' <<<"$(job_block "$1")"; }
# step_if <job> <step name>: the if: line of the named step, empty when it has none
step_if() {
  job_block "$1" | awk -v name="      - name: $2" '
    $0 == name { inside = 1; next }
    inside && /^      - / { exit }
    inside && /^        if: / { sub(/^        if: /, ""); print }
  '
}

# The test job writes each test project's results with VSTest's trx and html loggers, one file of each named after the
# project (tests/Directory.Build.targets), and uploads them as test-results also when a test fails (#1376): the Pages
# site (tools/ci/reports-pages.sh) lists them.
test_job=$(job_block test)
expect "test writes the trx and html results of each test project (-p:FitLifeTestResults=true)" \
  grep -qE '^        run: tools/ci/summarize.sh test .* dotnet test .*-p:FitLifeTestResults=true' <<<"$test_job"
expect "tests/Directory.Build.targets names the trx and html files after the test project" \
  grep -qF '<VSTestLogger>trx%3BLogFileName=$(MSBuildProjectName).trx;html%3BLogFileName=$(MSBuildProjectName).html</VSTestLogger>' \
  "$root/tests/Directory.Build.targets"
expect "test uploads the test results also when a test fails" test "$(step_if test "Upload the test results")" = '${{ !cancelled() }}'
expect "the test results are the artifact test-results, the trx and html files in TestResults/" \
  bash -c 'grep -qxF "          name: test-results" <<<"$1" && grep -qxF "            TestResults/*.trx" <<<"$1" &&
    grep -qxF "            TestResults/*.html" <<<"$1"' _ "$test_job"

pr_gate=$(job_block pr-gate)
expect "ci.yml has a pr-gate job (stack-check and diff-scan)" test -n "$pr_gate"
expect "pr-gate runs on pull requests only" grep -qF "if: github.event_name == 'pull_request'" <<<"$pr_gate"
expect "pr-gate checks out the full history" grep -qE 'fetch-depth: 0' <<<"$pr_gate"
expect "pr-gate can read pull requests and label them" \
  bash -c 'grep -qE "issues: write" <<<"$1" && grep -qE "pull-requests: write" <<<"$1" && grep -qE "contents: read" <<<"$1"' _ "$pr_gate"
expect "pr-gate's timeout is the sum of stack-check's and diff-scan's" \
  test "$(timeout_of pr-gate)" -eq "$(($(timeout_of stack-check) + $(timeout_of diff-scan)))"
expect "pr-gate adds the review labels even when a scan step fails" \
  grep -qF "if: \${{ !cancelled() && steps.scan.outputs.labels != '' }}" <<<"$pr_gate"
expect "pr-gate scans the diff even when stack-check fails" \
  test "$(step_if pr-gate "Scan the lines this PR adds")" = '${{ !cancelled() }}'

format_contract=$(job_block format-contract)
expect "ci.yml has a format-contract job" test -n "$format_contract"
expect "format-contract runs only after a green build" \
  bash -c 'grep -qE "^    needs: \[plan, build\]" <<<"$1" && grep -qF "needs.build.result == '"'success'"'" <<<"$1"' _ "$format_contract"
expect "format-contract checks out the full history (oasdiff needs the release tags)" grep -qE 'fetch-depth: 0' <<<"$format_contract"
expect "format-contract's timeout is the sum of format's and contract's" \
  test "$(timeout_of format-contract)" -eq "$(($(timeout_of format) + $(timeout_of contract)))"
for step in "Regenerate the contracts and compare them with the commit" "No breaking change since each service's last release (oasdiff)"; do
  expect "format-contract runs \"$step\" also when formatting fails, not when restore failed" \
    test "$(step_if format-contract "$step")" = "\${{ !cancelled() && steps.restore.outcome == 'success' }}"
done

scripts_and_rules=$(job_block scripts-and-rules)
expect "ci.yml has a scripts-and-rules job" test -n "$scripts_and_rules"
expect "scripts-and-rules runs the static checks" grep -qE 'run: tools/ci/static-check\.sh$' <<<"$scripts_and_rules"
expect "scripts-and-rules checks the build rules also when a script test fails" \
  bash -c 'grep -qF "!cancelled() && " <<<"$1"' _ "$(step_if scripts-and-rules "Check that every build rule still fails the build")"
# run_block <job>: the first "run: |" block of a job, unindented
run_block() {
  job_block "$1" | awk '
    /^        run: \|$/ { inside = 1; next }
    inside && !/^          / && !/^$/ { exit }
    inside { sub(/^          /, ""); print }
  '
}
expect "scripts-and-rules runs the same test loop as ci-scripts" \
  bash -c 'test -n "$1" && test "$1" = "$2"' _ "$(run_block scripts-and-rules)" "$(run_block ci-scripts)"
folded_switch=0
grep -qE '^ +FITLIFE_MUTATION: "?1"?$' <<<"$scripts_and_rules" && folded_switch=1
expect "scripts-and-rules sets FITLIFE_MUTATION=1 exactly when ci-scripts does" test "$folded_switch" = "$(grep -cE '^ +FITLIFE_MUTATION: "?1"?$' <<<"$(job_block ci-scripts)")"

# The code style rules (#12) are checked when a file that decides them changes (#1034), in scripts-and-rules (#606)
# rather than a job of their own. The plan says when, through style_plan in tools/ci/changes.sh, and fails open.
style_step="Check that every code style rule still fails the build"
# step_timeout <job> <step name>: the timeout-minutes of the named step, empty when it has none
step_timeout() {
  job_block "$1" | awk -v name="      - name: $2" '
    $0 == name { inside = 1; next }
    inside && /^      - / { exit }
    inside && /^        timeout-minutes: / { sub(/^        timeout-minutes: /, ""); sub(/ .*/, ""); print }
  '
}
expect "scripts-and-rules runs tools/ci/check-style-rules.sh through summarize.sh with a hint" \
  grep -qE 'run: tools/ci/summarize\.sh style-rules "[^"]+" -- tools/ci/check-style-rules\.sh$' <<<"$scripts_and_rules"
expect "scripts-and-rules checks the style rules unless the plan says skip, also when a script test fails" \
  test "$(step_if scripts-and-rules "$style_step")" = "\${{ !cancelled() && needs.plan.outputs.style != 'skip' }}"
# The names in each service's CONTEXT.md "In code" column are in GLOSSARY.md (#517), checked on every run in
# scripts-and-rules (#1084): it takes a second, so it needs no plan, and it runs also when a script test fails
context_names_step="Check that every CONTEXT.md name is in the glossary"
expect "scripts-and-rules runs tools/ci/check-context-names.sh through summarize.sh with a hint" \
  grep -qE 'run: tools/ci/summarize\.sh context-names "[^"]+" -- tools/ci/check-context-names\.sh$' <<<"$scripts_and_rules"
expect "scripts-and-rules checks the CONTEXT.md names also when a script test fails" \
  test "$(step_if scripts-and-rules "$context_names_step")" = "\${{ !cancelled() }}"
style_timeout=$(step_timeout scripts-and-rules "$style_step")
expect "the style rules step has its own timeout" grep -qE '^[0-9]+$' <<<"$style_timeout"
expect "scripts-and-rules's timeout is the sum of ci-scripts's, build-rules's and the style rules step's" \
  test "$(timeout_of scripts-and-rules)" -eq \
  "$(($(timeout_of ci-scripts) + $(timeout_of build-rules) + ${style_timeout:-0}))"
plan_job=$(job_block plan)
expect "plan outputs style from its plan step" grep -qF 'style: ${{ steps.plan.outputs.style }}' <<<"$plan_job"
expect "plan pipes the PR's diff into style_plan of tools/ci/changes.sh" \
  grep -qE 'git diff --no-renames --name-only "\$BASE_SHA\.\.\.\$HEAD_SHA" \| bash -c '"'"'\. tools/ci/changes\.sh && style_plan'"'"'\)' <<<"$plan_job"
expect "plan prints style=run when that pipe fails (fail open)" \
  bash -c 'grep -qF "|| style=run" <<<"$1" && grep -qF "echo \"style=\$style\" >> \"\$GITHUB_OUTPUT\"" <<<"$1"' _ "$plan_job"

# The folded jobs keep each check's summarize.sh name and hint, so a failure still says which check failed.
# same_summarize_line <old job> <new job> <script>: both jobs run <script> through the same summarize.sh line
same_summarize_line() {
  local old new
  old=$(grep -E "run: tools/ci/summarize\.sh .* -- (tools/ci/)?$3" <<<"$(job_block "$1")")
  new=$(grep -E "run: tools/ci/summarize\.sh .* -- (tools/ci/)?$3" <<<"$(job_block "$2")")
  test -n "$old" && test "$(sed 's/^ *//' <<<"$old")" = "$(sed 's/^ *//' <<<"$new")"
}
for triple in stack-check:pr-gate:stack-check.sh diff-scan:pr-gate:diff-scan.sh \
  format:format-contract:'dotnet format' contract:format-contract:check-contracts.sh \
  contract:format-contract:oasdiff-breaking.sh build-rules:scripts-and-rules:check-build-rules.sh; do
  IFS=: read -r old new script <<<"$triple"
  expect "$new runs $script with $old's summarize.sh name and hint" same_summarize_line "$old" "$new" "$script"
done

# Every job stops after a bounded time, so a hang can't hold a runner for GitHub's default of 360 minutes (issue #276).
# jobs_without_timeout <workflow file>: the names of the jobs that set no timeout-minutes
jobs_without_timeout() {
  awk '
    /^jobs:/ { in_jobs = 1; next }
    in_jobs && /^[^ #]/ { in_jobs = 0 }
    in_jobs && /^  [A-Za-z0-9_-]+:/ { if (job != "" && !has) print job; job = $1; sub(/:$/, "", job); has = 0; next }
    in_jobs && /^    timeout-minutes: [0-9]+$/ { has = 1 }
    # A job that calls a reusable workflow (uses:) cannot set timeout-minutes; the called job sets it (#319)
    in_jobs && /^    uses: \.\/\.github\/workflows\/[A-Za-z0-9_-]+\.ya?ml$/ { has = 1 }
    END { if (job != "" && !has) print job }
  ' "$1"
}
for workflow in "$root"/.github/workflows/*.yml; do
  name=$(basename "$workflow")
  missing=$(jobs_without_timeout "$workflow" | tr '\n' ' ')
  expect "every job in $name sets timeout-minutes${missing:+ (missing: $missing)}" test -z "$missing"
done

# Service PRs with Testcontainers integration tests run mutation for 8-20 min (max 20.2 min), so a 10-minute limit cancels them (issue #335).
mutation_timeout=$(sed -n 's/^    timeout-minutes: \([0-9][0-9]*\)$/\1/p' <<<"$(job_block mutation)")
expect "mutation sets timeout-minutes of at least 30 (issue #335)" test "${mutation_timeout:-0}" -ge 30

# Mutation testing is switched on by FITLIFE_MUTATION=1 alone, so CI and local runs of the script tests agree (issue #461).
# The mutation job runs only with its original condition; ci-scripts sets FITLIFE_MUTATION=1 only then.
mutation_enabled=0
grep -qF "if: github.event_name == 'pull_request'" <<<"$(job_block mutation)" && mutation_enabled=1
ci_scripts_switch=0
grep -qE '^ +FITLIFE_MUTATION: "?1"?$' <<<"$(job_block ci-scripts)" && ci_scripts_switch=1
expect "ci-scripts sets FITLIFE_MUTATION=1 exactly when the mutation job runs (job: $mutation_enabled, ci-scripts: $ci_scripts_switch)" \
  test "$mutation_enabled" = "$ci_scripts_switch"
expect "ci-scripts runs every tools/ci/*.test.sh, with no special case for mutation.test.sh" \
  bash -c '! grep -qF "mutation.test.sh" <<<"$1"' _ "$(job_block ci-scripts | grep -v '^ *#\|- uses:')"
if [ "$mutation_enabled" = 0 ]; then
  # The 30 s limit needs GNU timeout (gtimeout from Homebrew); macOS has none, and there the case runs without it (#830).
  limit=$(command -v timeout || command -v gtimeout || true)
  skipped=$(env -u FITLIFE_MUTATION ${limit:+"$limit" 30} "$root/tools/ci/mutation.test.sh" 2>&1)
  skipped_status=$?
  expect "a local run of mutation.test.sh exits 0 while mutation is disabled (got $skipped_status)" test "$skipped_status" -eq 0
  expect "a local run of mutation.test.sh says it is skipped while mutation is disabled" \
    grep -qF "skipped: mutation testing is disabled" <<<"$skipped"
fi

# A hanging test is killed after 5 minutes and named, without a dump file (issue #276).
hang_flags='--blame-hang-timeout 5m --blame-hang-dump-type none'
expect "ci.yml's test step passes $hang_flags" \
  grep -qF "dotnet test -c Release --no-build $hang_flags" <<<"$(job_block test)"
expect "tdd-check.yml's TEST_CMD passes $hang_flags in both runs" \
  test "$(grep -cF "TEST_CMD: dotnet test -c Release $hang_flags" "$root/.github/workflows/tdd-check.yml")" -eq 2

# A red CI run names the failing script or check and its first error in gh run view (issue #376).
# The ci-scripts loop annotates each failing script by name.
expect "ci-scripts annotates each failing script as ::error title=ci-scripts::<script> failed" \
  grep -qF 'echo "::error title=ci-scripts::$test failed' <<<"$(job_block ci-scripts)"
# The other checks run through tools/ci/summarize.sh with a hint, so a failure gets an annotation and a summary.
# runs_through_summarize <job> <check> <script>: the job runs <script> as summarize.sh <check> "<hint>" -- <script>
runs_through_summarize() {
  grep -qE "run: tools/ci/summarize\.sh $2 \"[^\"]+\" -- tools/ci/$3\$" <<<"$(job_block "$1")"
}
for pair in stack-check:stack-check.sh mutation:mutation.sh build-rules:check-build-rules.sh \
  contract:check-contracts.sh contract:oasdiff-breaking.sh diff-scan:diff-scan.sh; do
  job=${pair%%:*} script=${pair#*:}
  expect "$job runs tools/ci/$script through summarize.sh with a hint" runs_through_summarize "$job" "$job" "$script"
done

# The ci-scripts job prints only what is wrong: FAIL lines and one summary per script; VERBOSE=1 adds the PASS lines (issue #375).
# Runs the job's own run block on a copy of tools/ci/test-report.sh and one *.test.sh with a passing and a failing case.
ci_scripts_run=$(job_block ci-scripts | awk '
  /^        run: \|$/ { inside = 1; next }
  inside && /^      - / { exit }
  inside { sub(/^          /, ""); print }
')
job_repo=$(mktemp -d)
trap 'rm -rf "$job_repo"' EXIT
mkdir -p "$job_repo/tools/ci"
cp "$root/tools/ci/test-report.sh" "$job_repo/tools/ci/"
printf '%s\n' '#!/usr/bin/env bash' '. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"' \
  'echo "PASS  one"' 'echo "FAIL  two: expected 1, got 2"' 'exit 1' >"$job_repo/tools/ci/sample.test.sh"
chmod +x "$job_repo/tools/ci/sample.test.sh"
# A tools/dev test of any name, to see that the job picks it up without being edited (issue #488).
mkdir -p "$job_repo/tools/dev"
printf '%s
' '#!/usr/bin/env bash' 'echo "FAIL  dev tool case"' 'exit 1' >"$job_repo/tools/dev/any-name.test.sh"
chmod +x "$job_repo/tools/dev/any-name.test.sh"
quiet=$(cd "$job_repo" && env -u TEST_REPORT_RAW -u VERBOSE bash -c "$ci_scripts_run" 2>&1)
verbose=$(cd "$job_repo" && env -u TEST_REPORT_RAW VERBOSE=1 bash -c "$ci_scripts_run" 2>&1)
expect "ci-scripts hides the PASS lines by default" bash -c '! grep -q "^PASS" <<<"$1"' _ "$quiet"
expect "ci-scripts prints the FAIL lines by default" grep -qxF "FAIL  two: expected 1, got 2" <<<"$quiet"
expect "ci-scripts prints one summary line per script" grep -qxF "2 cases, 1 failed" <<<"$quiet"
expect "ci-scripts with VERBOSE=1 prints the PASS lines" grep -qxF "PASS  one" <<<"$verbose"
expect "ci-scripts with VERBOSE=1 prints the FAIL lines" grep -qxF "FAIL  two: expected 1, got 2" <<<"$verbose"
expect "ci-scripts runs every tools/dev/*.test.sh" grep -qxF "FAIL  dev tool case" <<<"$quiet"
expect "ci-scripts annotates a failing tools/dev test by name"   grep -qF "::error title=ci-scripts::tools/dev/any-name.test.sh failed" <<<"$quiet"

# pages-a11y.test.sh needs Node 22 or newer (jsdom, #1363): both jobs that run the script tests set it up
for job in ci-scripts scripts-and-rules; do
  expect "$job sets up Node 22 for pages-a11y.test.sh" \
    bash -c 'grep -q "uses: actions/setup-node@" <<<"$1" && grep -qE "node-version: \"?22\"?$" <<<"$1"' _ "$(job_block "$job")"
done

exit "$failures"
