#!/usr/bin/env bash
# Checks .github/workflows/reports-pages.yml and tools/ci/reports-pages.sh for issue #771: the coverage and Newman
# reports of develop go to GitHub Pages after a push run of CI or api-tests on develop (never a pull request) and
# nightly for the stats page (#1185), with SHA-pinned upload/deploy actions, and pages: write, id-token: write,
# contents: read on the deploy job only. The index links each report with a sentence on what it shows, its develop
# commit and date, and a stale mark past 3 days (#1361), and links the stats page (tools/ci/stats-pages.sh) and the TDD
# page (tools/ci/tdd-pages.sh, #1378; needs the whole history); a page that fails only warns. The index also has one
# table with every test suite's newest result: each test project from its trx file (test-results, #1376) and each Newman
# collection from its junit file (newman-reports), with kind, passed, failed, skipped and its report; a missing artifact
# leaves its rows out and is named on the index (#1377). The flow screenshots page: #1379. The browser test report: #1383.
# Usage: tools/ci/reports-pages.test.sh   (from anywhere in the repo; exit 0 = all pass)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
test_report_needs_python3
set -uo pipefail

cd "$(git -C "$(dirname "$0")" rev-parse --show-toplevel)" || exit 2
file=.github/workflows/reports-pages.yml
script=tools/ci/reports-pages.sh
failures=0

# 1. The workflow
if [ ! -f "$file" ]; then
  fail "$file exists"
else
  python3 -I - "$file" <<'PY' || failures=$((failures + 1))
import re
import sys
import yaml

with open(sys.argv[1], encoding="utf-8") as f:
    workflow = yaml.safe_load(f)

failures = []

def check(ok, message):
    print(("PASS  " if ok else "FAIL  ") + message)
    if not ok:
        failures.append(message)

triggers = workflow.get(True, workflow.get("on", {}))  # YAML reads a bare `on` as True
check(sorted(triggers) == ["schedule", "workflow_run"],
      f"the triggers are workflow_run and schedule, never pull_request (found {sorted(triggers)})")
schedule = triggers.get("schedule") or []
check(len(schedule) == 1 and re.fullmatch(r"\d+ \d+ \* \* \*", str(schedule[0].get("cron", ""))) is not None,
      f"it also runs nightly, for the stats page (found {schedule})")
run = triggers.get("workflow_run") or {}
check(sorted(run.get("workflows") or []) == ["CI", "api-tests", "browser-tests"],
      f"it runs after CI, api-tests and browser-tests, so the flow screenshots show the same night (#1379) (found {run.get('workflows')})")
check(run.get("types") == ["completed"], f"it runs when they have completed (found {run.get('types')})")
check(run.get("branches") == ["develop"], f"it runs for develop only (found {run.get('branches')})")

check(workflow.get("permissions") == {}, f"the workflow grants no permissions by default (found {workflow.get('permissions')})")
concurrency = workflow.get("concurrency") or {}
check(bool(concurrency.get("group")) and concurrency.get("cancel-in-progress") is False,
      f"one deploy at a time, a running deploy is not cancelled (found {concurrency})")

jobs = workflow.get("jobs") or {}
# Not build or deploy: a check run of the develop commit named like the required check `build` would read as it
# (tools/ci/develop-red.sh matches check names).
check(sorted(jobs) == ["pages-build", "pages-deploy"], f"two jobs, pages-build and pages-deploy (found {sorted(jobs)})")
build = jobs.get("pages-build") or {}
deploy = jobs.get("pages-deploy") or {}

check("github.event.workflow_run.event == 'push'" in str(build.get("if", "")),
      f"build runs only after a push run, not a pull request from a branch named develop (found {build.get('if')!r})")
build_if = str(build.get("if", ""))
check(all(f"'{event}'" in build_if for event in ("push", "schedule", "workflow_dispatch")) and "pull_request" not in build_if,
      f"build runs after a push run, and after a browser-tests run from its schedule or by hand, never a pull request (#1379) (found {build_if!r})")
check("github.event_name == 'schedule'" in str(build.get("if", "")),
      f"build runs on the nightly schedule too, not skipped by the workflow_run condition (found {build.get('if')!r})")
check(deploy.get("needs") in ("pages-build", ["pages-build"]), f"deploy needs build (found {deploy.get('needs')})")
check(deploy.get("permissions") == {"pages": "write", "id-token": "write", "contents": "read"},
      f"deploy has pages: write, id-token: write, contents: read (found {deploy.get('permissions')})")
check(build.get("permissions") == {"actions": "read", "contents": "read", "issues": "read", "pull-requests": "read"},
      f"build only reads the runs, the repo, the issues and the pull requests (found {build.get('permissions')})")
check(((deploy.get("environment") or {}).get("name")) == "github-pages", "deploy uses the github-pages environment")
for name, job in jobs.items():
    check(isinstance(job.get("timeout-minutes"), int) and job["timeout-minutes"] <= 10,
          f"{name} stops after 10 minutes at most (found {job.get('timeout-minutes')})")
    for step in job.get("steps") or []:
        if "uses" in step:
            check(re.fullmatch(r"[\w.-]+/[\w.-]+@[0-9a-f]{40}", str(step["uses"])) is not None,
                  f"{step['uses']} is pinned to a full commit SHA")

def uses(job, action):
    return [s for s in job.get("steps") or [] if str(s.get("uses", "")).startswith(action + "@")]

runs = [s for s in build.get("steps") or [] if "tools/ci/reports-pages.sh" in str(s.get("run", ""))]
check(len(runs) == 1, "build runs tools/ci/reports-pages.sh")
checkout = uses(build, "actions/checkout")
check(len(checkout) == 1 and (checkout[0].get("with") or {}).get("fetch-depth") == 0,
      "build checks out the whole history (fetch-depth: 0), for the red: and green: commits of the TDD page (#1378)")
# The accessibility check of the generated pages (#1363): both pages, after the site is written and before it is
# uploaded; a finding is shown on the run but does not stop the deploy, and it is not a required check.
a11y = [s for s in build.get("steps") or [] if "tools/ci/pages-a11y.sh" in str(s.get("run", ""))]
check(len(a11y) == 1 and "site/index.html" in str(a11y[0].get("run")) and "site/stats/index.html" in str(a11y[0].get("run")),
      "build runs tools/ci/pages-a11y.sh on site/index.html and site/stats/index.html")
steps = build.get("steps") or []
check(len(a11y) == 1 and len(runs) == 1 and steps.index(runs[0]) < steps.index(a11y[0]),
      "the accessibility check runs after the site is written")
check(len(a11y) == 1 and "continue-on-error" not in a11y[0] and "::warning::pages-a11y" in str(a11y[0].get("run")),
      "a finding of the accessibility check is a warning and doesn't stop the deploy (no continue-on-error, diff-scan)")
upload = uses(build, "actions/upload-pages-artifact")
check(len(upload) == 1 and (upload[0].get("with") or {}).get("path") == "site",
      "build uploads site/ with actions/upload-pages-artifact")
check(len(uses(deploy, "actions/deploy-pages")) == 1, "deploy uses actions/deploy-pages")
sys.exit(1 if failures else 0)
PY
fi

# 2. The script, with gh stubbed: `gh run list` prints the runs in $STUB_DIR/<workflow file>.runs ("<id> <head sha>
# <created at>" per line, as the script's --jq makes them), and
# `gh run download <id> -n <artifact> -D <dir>` copies $STUB_DIR/<id>/<artifact>/ to <dir>, or fails when it is missing.
# Each call is logged to $STUB_DIR/gh.log.
if [ ! -x "$script" ]; then
  fail "$script exists and is executable"
else
  work=$(mktemp -d)
  trap 'rm -rf "$work"' EXIT
  cat > "$work/gh" <<'EOF'
#!/usr/bin/env bash
echo "gh $*" >> "$STUB_DIR/gh.log"
[ "$1 $2" = "run list" ] && { workflow=""; while [ $# -gt 0 ]; do [ "$1" = -w ] && workflow=$2; shift; done
  cat "$STUB_DIR/$workflow.runs" 2>/dev/null; exit 0; }
[ "$1 $2" = "run download" ] || exit 1
id=$3 artifact="" dir=""
while [ $# -gt 0 ]; do case $1 in -n) artifact=$2 ;; -D) dir=$2 ;; esac; shift; done
[ -d "$STUB_DIR/$id/$artifact" ] || { echo "no artifact $artifact in run $id" >&2; exit 1; }
mkdir -p "$dir" && cp -R "$STUB_DIR/$id/$artifact/." "$dir/"
EOF
  chmod +x "$work/gh"
  # Stub stats pages: one writes $SITE/stats/index.html, the other fails as stats-pages.sh does when the API does
  printf '#!/usr/bin/env bash\nmkdir -p "$SITE/stats" && echo "<html>stats</html>" > "$SITE/stats/index.html"\n' > "$work/stats-ok"
  printf '#!/usr/bin/env bash\necho "API rate limit exceeded" >&2\nexit 1\n' > "$work/stats-fail"
  chmod +x "$work/stats-ok" "$work/stats-fail"
  # Stub TDD pages (#1378): one writes $SITE/tdd/index.html, the other fails as tdd-pages.sh does on a shallow checkout
  printf '#!/usr/bin/env bash\nmkdir -p "$SITE/tdd" && echo "<html>tdd</html>" > "$SITE/tdd/index.html"\n' > "$work/tdd-ok"
  printf '#!/usr/bin/env bash\necho "tdd-pages: the checkout is shallow" >&2\nexit 1\n' > "$work/tdd-fail"
  chmod +x "$work/tdd-ok" "$work/tdd-fail"

  # setup <case>: a fresh stub dir in $stub; then run_script runs the script there, its exit code in $status
  setup() { stub="$work/$1"; mkdir -p "$stub"; }
  now=2026-12-10T12:00:00Z # the time the site is built; a report from before 2026-12-07T12:00Z is stale
  li() { grep "href=\"$1\"" "$stub/site/index.html" 2>/dev/null; } # li <href>: the index line that links to it
  artifact() { mkdir -p "$stub/$1/$2" && echo "<html>$3</html>" > "$stub/$1/$2/$3"; } # artifact <run> <name> <file>
  # results <run> <test project> <passed> <failed> <skipped>: its trx and html file in the run's test-results artifact,
  # the trx's Counters as VSTest writes them: a skipped test (NUnit [Ignore]) counts in total but not in executed, and
  # notExecuted stays 0 (checked with dotnet test on SDK 10.0.203, #1376)
  results() {
    artifact "$1" test-results "$2.html"
    printf '<?xml version="1.0" encoding="utf-8"?>\r\n<TestRun>\r\n  <ResultSummary outcome="Completed">\r\n    <Counters total="%s" executed="%s" passed="%s" failed="%s" error="0" timeout="0" aborted="0" inconclusive="0" passedButRunAborted="0" notRunnable="0" notExecuted="0" disconnected="0" warning="0" completed="0" inProgress="0" pending="0" />\r\n  </ResultSummary>\r\n</TestRun>\r\n' \
      $(($3 + $4 + $5)) $(($3 + $4)) "$3" "$4" > "$stub/$1/test-results/$2.trx"
  }
  # junit <run> <collection> <passed> <failed> <skipped>: its junit and html file in the run's newman-reports artifact,
  # the junit XML as Newman's junit reporter writes it: one <testsuite> per request under a <testsuites> root. One
  # testsuite per outcome proves the counts are summed over the testsuites, and one assertion per test.
  junit() {
    artifact "$1" newman-reports "$2.html"
    printf '<?xml version="1.0" encoding="UTF-8"?>\n<testsuites name="%s" tests="%s">\n  <testsuite name="passed assertions" tests="%s" failures="0" errors="0" time="0.1" />\n  <testsuite name="failed assertions" tests="%s" failures="%s" errors="0" time="0.1" />\n  <testsuite name="skipped assertions" tests="%s" failures="0" errors="0" skipped="%s" time="0.1" />\n</testsuites>\n' \
      "$2" $(($3 + $4 + $5)) "$3" "$4" "$4" "$5" "$5" > "$stub/$1/newman-reports/$2.xml"
  }
  run_script() {
    (cd "$stub" && STUB_DIR="$stub" GH="$work/gh" REPO=o/r SITE=site STATS_PAGES="${stats_pages:-$work/stats-ok}" \
      TDD_PAGES="${tdd_pages:-$work/tdd-ok}" NOW=$now \
      "$OLDPWD/$script") > "$stub/out" 2>&1
    status=$?
  }

  setup both
  printf '11 1111111aaaaaaa 2026-12-09T05:00:00Z\n' > "$stub/ci.yml.runs"
  printf '22 2222222bbbbbbb 2026-12-08T20:30:00Z\n' > "$stub/api-tests.yml.runs"
  artifact 11 coverage-report index.html
  results 11 BookingService.Tests 4 0 0
  results 11 IdentityService.Tests 10 1 2
  results 11 BookingService.IntegrationTests 3 0 0
  results 11 MemberPortal.Browser.Tests 0 0 6
  junit 22 services-identity 12 0 0
  junit 22 e2e-booking-flow 5 1 0
  junit 22 mocks-account-registration.mock-tests 2 0 1
  junit 22 integration-booking-membership 7 0 0
  # The browser-tests runs (#1379): the newest is from a pull request, which never goes on the public site
  # The newest, 15, is a nightly run whose flow failed: it has no screenshots, but its test report (#1383)
  printf '15 1515151 2026-12-11T02:55:00Z schedule\n14 1414141 2026-12-10T03:10:00Z pull_request\n13 1313131 2026-12-10T02:50:00Z schedule\n' > "$stub/browser-tests.yml.runs"
  for shot in 3-booked 1-logged-in 5-cancelled 2-holdplan 4-mine-hold; do artifact 13 browser-flow-screenshots "$shot.png"; done
  artifact 14 browser-flow-screenshots 1-from-a-pull-request.png
  artifact 15 browser-test-report browser-tests.html && artifact 15 browser-test-report browser-tests.trx
  artifact 14 browser-test-report browser-tests.html && artifact 14 browser-test-report from-a-pull-request.trx
  run_script
  [ "$status" -eq 0 ] && pass "both reports found: exit 0" || { fail "both reports found: exit 0 (exit $status)"; test_report_tail out "$(cat "$stub/out")"; }
  index="$stub/site/index.html"
  [ -f "$stub/site/coverage/index.html" ] && pass "the coverage report is in site/coverage/" || fail "the coverage report is in site/coverage/"
  [ -f "$stub/site/newman/services-identity.html" ] && pass "the Newman reports are in site/newman/" || fail "the Newman reports are in site/newman/"
  grep -q 'href="coverage/index.html"' "$index" 2>/dev/null && pass "index.html links to the coverage report" || fail "index.html links to the coverage report"
  grep -q 'href="newman/services-identity.html"' "$index" 2>/dev/null && grep -q 'href="newman/e2e-booking-flow.html"' "$index" &&
    pass "index.html links to each Newman report" || fail "index.html links to each Newman report"
  grep -q 'href="stats/index.html"' "$index" 2>/dev/null && [ -f "$stub/site/stats/index.html" ] &&
    pass "index.html links to the stats page" || fail "index.html links to the stats page"
  grep -q 'href="tdd/index.html"' "$index" 2>/dev/null && [ -f "$stub/site/tdd/index.html" ] &&
    pass "index.html links to the TDD page" || fail "index.html links to the TDD page"
  li tdd/index.html | grep -q 'first red: commit' && li tdd/index.html | grep -q "href=\"https://github.com/o/r/commit/$(git rev-parse HEAD)\"" &&
    pass "the TDD link says what the page shows and the develop commit it is read from" ||
    fail "the TDD link says what the page shows and the develop commit it is read from"
  li coverage/index.html | grep -q 'share of the lines' && grep -q 'each assertion on the answer' "$index" &&
    li stats/index.html | grep -q 'counted from' &&
    pass "each report link says in a sentence what the report shows" || fail "each report link says in a sentence what the report shows"
  li coverage/index.html | grep -q 'href="https://github.com/o/r/commit/1111111aaaaaaa">1111111<' &&
    li coverage/index.html | grep -q '2026-12-09' &&
    grep -q 'href="https://github.com/o/r/commit/2222222bbbbbbb">2222222<' "$index" &&
    grep -q '2026-12-08' "$index" &&
    pass "each report link shows the develop commit and date it comes from" ||
    { fail "each report link shows the develop commit and date it comes from"; test_report_tail index "$(cat "$index")"; }
  li stats/index.html | grep -q '2026-12-10' && pass "the stats link shows the date the site was built" ||
    fail "the stats link shows the date the site was built"
  head=$(git rev-parse HEAD)
  li stats/index.html | grep -q "href=\"https://github.com/o/r/commit/$head\">${head:0:7}<" &&
    pass "the stats link shows the develop commit the site was built from" ||
    fail "the stats link shows the develop commit the site was built from"
  ! grep -qi 'stale' "$index" && pass "reports from the last 3 days are not marked stale" || fail "reports from the last 3 days are not marked stale"
  # Page structure (#1360): as the stats page, one main landmark, a viewport meta and the shared stylesheet
  [ "$(grep -o '<main>' "$index" 2>/dev/null | wc -l)" -eq 1 ] && [ "$(grep -o '</main>' "$index" 2>/dev/null | wc -l)" -eq 1 ] &&
    pass "index.html has its content in one <main>" || fail "index.html has its content in one <main>"
  grep -qF '<meta name="viewport" content="width=device-width, initial-scale=1">' "$index" 2>/dev/null &&
    pass "index.html has a viewport meta" || fail "index.html has a viewport meta"
  style=$(awk '/^<style>$/ { inside = 1; next } /^<\/style>/ { inside = 0 } inside' "$index" 2>/dev/null)
  [ -s tools/ci/pages.css ] && [ "$style" = "$(cat tools/ci/pages.css)" ] &&
    pass "index.html's stylesheet is tools/ci/pages.css, the same as the stats page's" ||
    fail "index.html's stylesheet is tools/ci/pages.css, the same as the stats page's"
  grep -qF 'a:focus-visible' "$index" 2>/dev/null && pass "index.html shows focus on every link with :focus-visible" ||
    fail "index.html shows focus on every link with :focus-visible"
  # The one test results table (#1377): every suite on the index, from the trx and the junit files
  [ "$(grep -o '<table>' "$index" 2>/dev/null | wc -l)" -eq 1 ] &&
    pass "index.html has one test results table" || fail "index.html has one test results table"
  grep -q '<caption>Test results from develop' "$index" 2>/dev/null &&
    grep -qF '<th scope="col">Suite</th><th scope="col">Kind</th><th scope="col">Passed</th><th scope="col">Failed</th><th scope="col">Skipped</th>' "$index" &&
    pass "the table has a caption and column headers" || fail "the table has a caption and column headers"
  [ -f "$stub/site/tests/BookingService.Tests.html" ] && [ -f "$stub/site/tests/IdentityService.Tests.html" ] &&
    pass "the html file of each test project is in site/tests/" || fail "the html file of each test project is in site/tests/"
  grep 'BookingService.Tests.html' "$index" 2>/dev/null | grep -qF '<td>unit</td><td>4</td><td>0</td><td>0</td>' &&
    grep 'IdentityService.Tests.html' "$index" | grep -qF '<td>unit</td><td>10</td><td>1 (failed)</td><td>2</td>' &&
    pass "each test project has a row with its kind, passed, failed and skipped tests from its trx file" ||
    { fail "each test project has a row with its kind, passed, failed and skipped tests from its trx file"; test_report_tail table "$(grep '<table>' "$index" 2>/dev/null)"; }
  grep 'BookingService.IntegrationTests.html' "$index" | grep -qF '<td>integration</td><td>3</td><td>0</td><td>0</td>' &&
    grep 'MemberPortal.Browser.Tests.html' "$index" | grep -qF '<td>end-to-end</td><td>0</td><td>0</td><td>6</td>' &&
    pass "a test project's kind comes from its name (integration, end-to-end)" ||
    fail "a test project's kind comes from its name (integration, end-to-end)"
  grep 'services-identity.html' "$index" | grep -qF '<td>API</td><td>12</td><td>0</td><td>0</td>' &&
    grep 'e2e-booking-flow.html' "$index" | grep -qF '<td>end-to-end</td><td>5</td><td>1 (failed)</td><td>0</td>' &&
    grep 'mocks-account-registration.mock-tests.html' "$index" | grep -qF '<td>mock</td><td>2</td><td>0</td><td>1</td>' &&
    grep 'integration-booking-membership.html' "$index" | grep -qF '<td>integration</td><td>7</td><td>0</td><td>0</td>' &&
    pass "each Newman collection has a row with the kind of its folder, from its junit file" ||
    { fail "each Newman collection has a row with the kind of its folder, from its junit file"; test_report_tail table "$(grep '<table>' "$index" 2>/dev/null)"; }
  grep -qF '<th scope="row">Total</th><td></td><td>43</td><td>2 (failed)</td><td>9</td>' "$index" 2>/dev/null &&
    pass "the table has a totals row over every suite" || fail "the table has a totals row over every suite"
  grep -q '<td>1 (failed)</td>' "$index" && grep -qF '<td>2 (failed)</td>' "$index" &&
    pass "a failed count above 0 is written in words" || fail "a failed count above 0 is written in words"
  grep -q 'href="tests/IdentityService.Tests.html"' "$index" && grep -q 'href="newman/services-identity.html"' "$index" &&
    pass "each suite's row links its report" || fail "each suite's row links its report"
  grep -q 'href="https://github.com/o/r/actions/runs/11"' "$index" && grep -q 'href="https://github.com/o/r/actions/runs/22"' "$index" &&
    pass "the table's sources name the CI and api-tests runs" || fail "the table's sources name the CI and api-tests runs"
  # The flow screenshots (#1379)
  flow="$stub/site/flow/index.html"
  li flow/index.html | grep -q 'href="https://github.com/o/r/actions/runs/13"' && li flow/index.html | grep -q '2026-12-10' &&
    li flow/index.html | grep -q 'screenshots' &&
    pass "index.html links to the flow screenshots, with the browser-tests run and date they come from" ||
    { fail "index.html links to the flow screenshots, with the browser-tests run and date they come from"; test_report_tail index "$(cat "$index")"; }
  [ -f "$stub/site/flow/1-logged-in.png" ] && [ -f "$stub/site/flow/5-cancelled.png" ] &&
    pass "the screenshots are in site/flow/" || fail "the screenshots are in site/flow/"
  [ "$(grep -o '<img src="[^"]*"' "$flow" 2>/dev/null | tr '\n' ' ')" = '<img src="1-logged-in.png" <img src="2-holdplan.png" <img src="3-booked.png" <img src="4-mine-hold.png" <img src="5-cancelled.png" ' ] &&
    pass "the flow page shows the screenshots in the order of their steps" ||
    { fail "the flow page shows the screenshots in the order of their steps"; test_report_tail page "$(cat "$flow" 2>/dev/null)"; }
  ! grep -q 'from-a-pull-request' "$flow" 2>/dev/null && ! grep -q '/runs/14' "$index" &&
    pass "a pull request's browser-tests run is skipped for the run before it" || fail "a pull request's browser-tests run is skipped for the run before it"
  [ "$(grep -c '<img src="[^"]*" alt="[^"]\{10,\}"' "$flow" 2>/dev/null)" -eq 5 ] &&
    grep -qF '<img src="4-mine-hold.png" alt="' "$flow" && grep '4-mine-hold.png' "$flow" | grep -q 'alt="[^"]*step 4[^"]*mine hold' &&
    pass "each screenshot has alt text with its step" || fail "each screenshot has alt text with its step"
  [ "$(grep -c '<figcaption>Step [1-5]: [a-z ]*</figcaption>' "$flow" 2>/dev/null)" -eq 5 ] && grep -qF '<figcaption>Step 2: holdplan</figcaption>' "$flow" &&
    pass "each screenshot has a caption with its step number and name" || fail "each screenshot has a caption with its step number and name"
  grep -q 'href="https://github.com/o/r/actions/runs/13"' "$flow" 2>/dev/null && grep -q '2026-12-10 02:50' "$flow" &&
    pass "the flow page names the browser-tests run (link) and its date" || fail "the flow page names the browser-tests run (link) and its date"
  [ "$(grep -o '<main>' "$flow" 2>/dev/null | wc -l)" -eq 1 ] && [ "$(grep -o '<h1>' "$flow" | wc -l)" -eq 1 ] && grep -q '<html lang="en">' "$flow" &&
    grep -qF '<meta name="viewport" content="width=device-width, initial-scale=1">' "$flow" &&
    [ "$(awk '/^<style>$/ { inside = 1; next } /^<\/style>/ { inside = 0 } inside' "$flow")" = "$(cat tools/ci/pages.css)" ] &&
    pass "the flow page has one <main>, one h1, a viewport meta and tools/ci/pages.css" ||
    fail "the flow page has one <main>, one h1, a viewport meta and tools/ci/pages.css"
  grep -qE '^img \{ max-width: 100%; height: auto; \}$' tools/ci/pages.css &&
    pass "pages.css fits a screenshot to the page's width, so a 1280-pixel screenshot doesn't overflow a phone" ||
    fail "pages.css fits a screenshot to the page's width, so a 1280-pixel screenshot doesn't overflow a phone"
  grep -q 'gh run list -R o/r -w browser-tests.yml -b develop -s success' "$stub/gh.log" &&
    pass "the screenshots come from successful browser-tests runs on develop" ||
    { fail "the screenshots come from successful browser-tests runs on develop"; test_report_tail log "$(cat "$stub/gh.log")"; }
  # The browser tests' own report (#1383): from the newest completed run on develop from its schedule or by hand, a
  # failed one included, so a failed night shows its failures
  [ -f "$stub/site/browser-tests/browser-tests.html" ] && [ -f "$stub/site/browser-tests/browser-tests.trx" ] &&
    ! [ -e "$stub/site/browser-tests/from-a-pull-request.trx" ] &&
    pass "the browser test report (html and trx) is in site/browser-tests/, from the nightly run, not the pull request's" ||
    fail "the browser test report (html and trx) is in site/browser-tests/, from the nightly run, not the pull request's"
  li browser-tests/browser-tests.html | grep -q 'href="browser-tests/browser-tests.trx"' &&
    li browser-tests/browser-tests.html | grep -q 'href="https://github.com/o/r/actions/runs/15"' &&
    li browser-tests/browser-tests.html | grep -q '2026-12-11 02:55' &&
    pass "index.html links the browser test report and its trx file, with the browser-tests run and date" ||
    { fail "index.html links the browser test report and its trx file, with the browser-tests run and date"; test_report_tail index "$(cat "$index")"; }
  grep -q 'gh run list -R o/r -w browser-tests.yml -b develop -s completed' "$stub/gh.log" &&
    pass "the browser test report comes from completed browser-tests runs, a failed one included" ||
    { fail "the browser test report comes from completed browser-tests runs, a failed one included"; test_report_tail log "$(cat "$stub/gh.log")"; }
  grep -q 'href="../browser-tests/browser-tests.html"' "$flow" 2>/dev/null &&
    grep '../browser-tests/browser-tests.html' "$flow" | grep -q 'href="https://github.com/o/r/actions/runs/15"' &&
    grep '../browser-tests/browser-tests.html' "$flow" | grep -q '2026-12-11 02:55' &&
    pass "the flow page links the browser test report, with its own run and date" ||
    { fail "the flow page links the browser test report, with its own run and date"; test_report_tail page "$(cat "$flow" 2>/dev/null)"; }
  a11y_out=$(tools/ci/pages-a11y.sh "$index" "$flow" 2>&1) &&
    pass "the index and the flow page, with the browser test report's lines, pass tools/ci/pages-a11y.sh (#1363)" ||
    { fail "the index and the flow page, with the browser test report's lines, pass tools/ci/pages-a11y.sh (#1363)"; test_report_tail a11y "$a11y_out"; }
  grep -q 'gh run list -R o/r -w ci.yml -b develop -e push -s completed' "$stub/gh.log" &&
    pass "the runs are completed push runs on develop" || { fail "the runs are completed push runs on develop"; test_report_tail log "$(cat "$stub/gh.log")"; }

  setup fallback
  printf '31 3131313 2026-12-09T05:00:00Z\n32 3232323 2026-12-08T05:00:00Z\n' > "$stub/ci.yml.runs"
  printf '41 4141414 2026-12-09T05:00:00Z\n' > "$stub/api-tests.yml.runs"
  artifact 32 coverage-report index.html
  junit 41 services-identity 2 0 0
  run_script
  [ "$status" -eq 0 ] && [ -f "$stub/site/coverage/index.html" ] &&
    pass "a newest run without the artifact (cancelled): the run before it is used" || fail "a newest run without the artifact (cancelled): the run before it is used (exit $status)"
  li coverage/index.html | grep -q '>3232323<' && li coverage/index.html | grep -q '2026-12-08' &&
    ! li coverage/index.html | grep -q '3131313' &&
    pass "a newest run without the artifact: the line shows the commit and date of the run used" ||
    fail "a newest run without the artifact: the line shows the commit and date of the run used"

  setup bad-date
  printf '81 8181818 yesterday
' > "$stub/ci.yml.runs"
  : > "$stub/api-tests.yml.runs"
  artifact 81 coverage-report index.html
  run_script
  grep -q '::warning::.*yesterday' "$stub/out" && pass "a run date that can't be read is a warning" ||
    fail "a run date that can't be read is a warning"

  setup stale
  printf '71 7171717 2026-12-07T11:00:00Z\n' > "$stub/ci.yml.runs"
  printf '72 7272727 2026-12-07T13:00:00Z\n' > "$stub/api-tests.yml.runs"
  artifact 71 coverage-report index.html
  junit 72 services-identity 2 0 0
  run_script
  li coverage/index.html | grep -q 'Stale: more than 3 days old' &&
    pass "a report older than 3 days is marked stale, in words" || fail "a report older than 3 days is marked stale, in words"
  ! grep 'Newman collections' "$stub/site/index.html" | grep -qi 'stale' &&
    pass "a report 3 days old or newer is not marked stale" || fail "a report 3 days old or newer is not marked stale"

  setup missing
  printf '51 5151515 2026-12-09T05:00:00Z\n' > "$stub/ci.yml.runs"
  : > "$stub/api-tests.yml.runs"
  artifact 51 coverage-report index.html
  run_script
  [ "$status" -eq 0 ] && grep -q 'href="coverage/index.html"' "$stub/site/index.html" 2>/dev/null &&
    pass "no Newman report: the coverage report is still published" || fail "no Newman report: the coverage report is still published (exit $status)"
  grep -qi 'newman.*not available' "$stub/site/index.html" 2>/dev/null && pass "index.html says the Newman report is not available" ||
    fail "index.html says the Newman report is not available"
  grep -q '::warning::' "$stub/out" && pass "a missing report is a warning in the run" || fail "a missing report is a warning in the run"
  grep -qi 'test results.*not available' "$stub/site/index.html" 2>/dev/null && ! grep -q 'href="tests/' "$stub/site/index.html" &&
    pass "no test results: index.html says they are not available" || fail "no test results: index.html says they are not available"
  grep -q '::warning::.*test-results' "$stub/out" && pass "no test results: a warning in the run" ||
    fail "no test results: a warning in the run"
  grep -qi 'flow screenshots.*not available' "$stub/site/index.html" 2>/dev/null && ! grep -q 'href="flow/' "$stub/site/index.html" &&
    grep -q '::warning::.*browser-flow-screenshots' "$stub/out" &&
    pass "no flow screenshots: a warning, and index.html says they are not available" ||
    fail "no flow screenshots: a warning, and index.html says they are not available"
  grep -qi 'browser test report.*not available' "$stub/site/index.html" 2>/dev/null && ! grep -q 'href="browser-tests/' "$stub/site/index.html" &&
    grep -q '::warning::.*browser-test-report' "$stub/out" &&
    pass "no browser test report: a warning, and index.html says it is not available" ||
    fail "no browser test report: a warning, and index.html says it is not available"
  ! grep -q '<table>' "$stub/site/index.html" && pass "no test results and no Newman reports: no empty table" ||
    fail "no test results and no Newman reports: no empty table"

  setup missing-tests
  printf '52 5252525 2026-12-09T05:00:00Z\n' > "$stub/ci.yml.runs"
  printf '53 5353535 2026-12-08T20:30:00Z\n' > "$stub/api-tests.yml.runs"
  artifact 52 coverage-report index.html
  junit 53 services-identity 2 0 0
  run_script
  [ "$status" -eq 0 ] && grep -q 'services-identity.html' "$stub/site/index.html" &&
    pass "no test results: the Newman rows are still in the table" || fail "no test results: the Newman rows are still in the table (exit $status)"
  grep -qi 'test results.*not available' "$stub/site/index.html" && ! grep -q 'href="tests/' "$stub/site/index.html" &&
    pass "no test results: its rows are left out and it is named on the index" ||
    fail "no test results: its rows are left out and it is named on the index"

  setup missing-newman
  printf '54 5454545 2026-12-09T05:00:00Z\n' > "$stub/ci.yml.runs"
  : > "$stub/api-tests.yml.runs"
  artifact 54 coverage-report index.html
  results 54 BookingService.Tests 4 0 0
  run_script
  [ "$status" -eq 0 ] && grep -q 'BookingService.Tests.html' "$stub/site/index.html" &&
    pass "no Newman report: the test project rows are still in the table" || fail "no Newman report: the test project rows are still in the table (exit $status)"
  grep -qi 'newman.*not available' "$stub/site/index.html" && ! grep -q 'href="newman/' "$stub/site/index.html" &&
    pass "no Newman report: its rows are left out and it is named on the index" ||
    fail "no Newman report: its rows are left out and it is named on the index"
  grep -q '::warning::.*newman' "$stub/out" && pass "no Newman report: a warning in the run" ||
    fail "no Newman report: a warning in the run"

  setup stats-failing
  printf '61 6161616 2026-12-09T05:00:00Z\n' > "$stub/ci.yml.runs"
  printf '62 6262626 2026-12-09T05:00:00Z\n' > "$stub/api-tests.yml.runs"
  artifact 61 coverage-report index.html
  junit 62 services-identity 2 0 0
  stats_pages=$work/stats-fail run_script
  [ "$status" -eq 0 ] && pass "the stats page fails: exit 0" || { fail "the stats page fails: exit 0 (exit $status)"; test_report_tail out "$(cat "$stub/out")"; }
  grep -q 'href="coverage/index.html"' "$stub/site/index.html" 2>/dev/null && grep -q 'href="newman/services-identity.html"' "$stub/site/index.html" &&
    pass "the stats page fails: the reports are still published" || fail "the stats page fails: the reports are still published"
  grep -qi 'stats page.*not available' "$stub/site/index.html" 2>/dev/null && ! grep -q 'href="stats/' "$stub/site/index.html" &&
    pass "the stats page fails: index.html says it is not available" || fail "the stats page fails: index.html says it is not available"
  grep -q '::warning::.*stats' "$stub/out" && pass "the stats page fails: a warning in the run" || fail "the stats page fails: a warning in the run"
  grep -qF '${STATS_PAGES:-$(dirname "$0")/stats-pages.sh}' "$script" &&
    pass "reports-pages.sh calls tools/ci/stats-pages.sh" || fail "reports-pages.sh calls tools/ci/stats-pages.sh"

  setup tdd-failing
  printf '91 9191919 2026-12-09T05:00:00Z\n' > "$stub/ci.yml.runs"
  printf '92 9292929 2026-12-09T05:00:00Z\n' > "$stub/api-tests.yml.runs"
  artifact 91 coverage-report index.html
  junit 92 services-identity 2 0 0
  tdd_pages=$work/tdd-fail run_script
  [ "$status" -eq 0 ] && pass "the TDD page fails: exit 0" || { fail "the TDD page fails: exit 0 (exit $status)"; test_report_tail out "$(cat "$stub/out")"; }
  grep -q 'href="coverage/index.html"' "$stub/site/index.html" 2>/dev/null && grep -q 'href="stats/index.html"' "$stub/site/index.html" &&
    pass "the TDD page fails: the reports and the stats page are still published" ||
    fail "the TDD page fails: the reports and the stats page are still published"
  grep -qi 'TDD page.*not available' "$stub/site/index.html" 2>/dev/null && ! grep -q 'href="tdd/' "$stub/site/index.html" &&
    pass "the TDD page fails: index.html says it is not available" || fail "the TDD page fails: index.html says it is not available"
  grep -q '::warning::.*TDD page' "$stub/out" && pass "the TDD page fails: a warning in the run" || fail "the TDD page fails: a warning in the run"
  grep -qF '${TDD_PAGES:-$(dirname "$0")/tdd-pages.sh}' "$script" &&
    pass "reports-pages.sh calls tools/ci/tdd-pages.sh" || fail "reports-pages.sh calls tools/ci/tdd-pages.sh"

  setup none
  : > "$stub/ci.yml.runs"
  : > "$stub/api-tests.yml.runs"
  run_script
  [ "$status" -ne 0 ] && pass "no report at all: the script fails, so nothing empty is deployed" || fail "no report at all: the script fails, so nothing empty is deployed"

  setup no-repo
  (cd "$stub" && STUB_DIR="$stub" GH="$work/gh" REPO="" "$OLDPWD/$script") > /dev/null 2>&1
  [ $? -eq 2 ] && pass "no REPO: exit 2" || fail "no REPO: exit 2"
fi

exit $(( failures > 0 ))
