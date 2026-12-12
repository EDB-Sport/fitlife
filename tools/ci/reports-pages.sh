#!/usr/bin/env bash
# Builds the GitHub Pages site of the develop reports (#771); .github/workflows/reports-pages.yml deploys it.
# It downloads the newest coverage report (artifact coverage-report of ci.yml), the newest test results (artifact
# test-results of ci.yml, a trx and an html file per test project, #1376) and the newest Newman reports (artifact
# newman-reports of api-tests.yml, an html and a junit file per collection) from completed push runs on develop, and
# writes an index.html with one table of the newest result of every test suite: a row per .NET test project, from its
# trx file, and per Postman collection, from its junit file, with kind, passed, failed, skipped and a link to the
# suite's report, plus a totals row (#1377). A run without the artifact (cancelled, expired) is skipped for the run
# before it, up to 5 runs back. A missing report is a warning and is named on the index page; its rows are left out;
# with no report at all the script fails, so an empty site is never deployed. Then it writes the stats page into
# stats/ (tools/ci/stats-pages.sh, #1185) and links it; a stats page that fails is a warning too, named on the index
# page, and the reports are still deployed. Each link says in a sentence what the report shows, and the develop commit
# and date it comes from; a report more than 3 days old is marked stale, in words (#1361). The index page has one
# <main>, a viewport meta and tools/ci/pages.css, the stats page's stylesheet (#1360). Last it writes the TDD page into
# tdd/ (tools/ci/tdd-pages.sh, #1378: each issue's first red: and green: commit, from the git history, so the checkout
# needs fetch-depth: 0) and links it; a TDD page that fails is a warning too, named on the index page. The
# reserve-and-cancel flow's screenshots (artifact browser-flow-screenshots of browser-tests.yml, #1379) come from the
# newest successful run on develop from its schedule or by hand, never a pull request, and get a page, flow/index.html,
# with each screenshot in step order, its alt text and caption. The browser tests' own report (artifact
# browser-test-report, a trx and an html file, #1383) comes from the newest completed run on develop from its schedule or
# by hand, a failed one included, and is linked from the index and the flow page; a missing one is a warning.
# Usage: REPO=<owner/name> tools/ci/reports-pages.sh   (SITE names the output folder, default site; GH names another
#        gh; STATS_PAGES another stats script; TDD_PAGES another TDD page script; NOW fixes the time, e.g. 2026-12-10T12:00:00Z). Tests: reports-pages.test.sh
#   exit 0  site written; 1  no report found (gh failing included); 2  REPO is missing, NOW is not a time, or jq or python3 is missing
set -uo pipefail

gh_cmd=${GH:-gh}
here=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
repo=${REPO:-}
site=${SITE:-site}
if [ -z "$repo" ]; then
  echo "usage: REPO=<owner/name> tools/ci/reports-pages.sh" >&2
  exit 2
fi
command -v jq >/dev/null || { echo "reports-pages.sh needs jq" >&2; exit 2; }
command -v python3 >/dev/null || { echo "reports-pages.sh needs python3" >&2; exit 2; }

# Times with jq, not date -d, which BSD date (macOS) doesn't have.
# seconds <ISO time>: its epoch seconds; fails when it isn't one. stamp <epoch seconds>: "YYYY-MM-DD HH:MM", UTC.
seconds() { jq -nre --arg t "$1" '$t | fromdateiso8601' 2>/dev/null; }
stamp() { jq -nr --argjson s "$1" '$s | strftime("%Y-%m-%d %H:%M")'; }
if [ -n "${NOW:-}" ]; then
  now=$(seconds "$NOW") || { echo "reports-pages: NOW is not a time like 2026-12-10T12:00:00Z: $NOW" >&2; exit 2; }
else
  now=$(jq -n 'now | floor')
fi

# download <workflow file> <artifact> <folder> [<events> [<status>]]: prints "<run id> <head sha> <created at>" of the
# run the artifact came from; non-zero when none has it. Without <events>, completed push runs; with them (e.g.
# "schedule workflow_dispatch"), runs of those events with <status> (default success), so a pull request's run never
# reaches the public site.
download() {
  local runs id sha created event
  if [ -z "${4:-}" ]; then
    runs=$("$gh_cmd" run list -R "$repo" -w "$1" -b develop -e push -s completed -L 5 --json databaseId,headSha,createdAt \
      --jq '.[] | "\(.databaseId) \(.headSha) \(.createdAt) push"')
  else
    runs=$("$gh_cmd" run list -R "$repo" -w "$1" -b develop -s "${5:-success}" -L 5 --json databaseId,headSha,createdAt,event \
      --jq '.[] | "\(.databaseId) \(.headSha) \(.createdAt) \(.event)"')
  fi || { echo "::warning::reports-pages: could not list the runs of $1" >&2; return 1; }
  while read -r id sha created event; do
    [ -n "$id" ] || continue
    case " ${4:-push} " in *" ${event:-push} "*) ;; *) continue ;; esac
    rm -rf "$3"
    if "$gh_cmd" run download "$id" -R "$repo" -n "$2" -D "$3" </dev/null >/dev/null 2>&1; then
      echo "$id $sha $created"
      return 0
    fi
  done <<< "$runs"
  rm -rf "$3"
  return 1
}

# origin <run name> <run id> <head sha> <created at>: where a report comes from, for its line on the index page
origin() {
  local created_s
  created_s=$(seconds "$4") ||
    { echo "::warning::reports-pages: the $1 run $2 has a date that can't be read ($4), so it is never marked stale" >&2
      created_s=$now; }
  printf 'From develop commit <a href="https://github.com/%s/commit/%s">%s</a> of %s UTC (<a href="%s/%s">%s run %s</a>).' \
    "$repo" "$3" "${3:0:7}" "$(stamp "$created_s")" "$run_url" "$2" "$1" "$2"
  [ $((now - created_s)) -gt $((3 * 24 * 3600)) ] && printf ' <strong>Stale: more than 3 days old.</strong>'
}

rm -rf "$site"
mkdir -p "$site"
found=0
run_url="https://github.com/$repo/actions/runs"

if coverage_run=$(download ci.yml coverage-report "$site/coverage"); then
  # shellcheck disable=SC2086 # the run's id, sha and date are three words
  coverage="<li><a href=\"coverage/index.html\">Coverage report</a>: the share of the lines and branches of the C# code that the unit and integration tests run (dotnet test, ReportGenerator). A covered line is run by a test, not necessarily checked by one. $(origin CI $coverage_run)</li>"
  found=$((found + 1))
else
  echo "::warning::reports-pages: no coverage-report artifact in the last push runs of ci.yml on develop"
  coverage="<li>Coverage report: not available</li>"
fi

# counter <name> <trx file>: the value of one attribute of the trx file's <Counters> element, 0 when it has none
counter() {
  local value
  value=$(tr -d '\r' < "$2" | grep -o '<Counters [^>]*>' | head -n 1 | grep -o " $1=\"[0-9]*\"" | tr -dc '0-9')
  echo "${value:-0}"
}

# project_kind <test project>: the kind of a test project, from its name (tests/Directory.Build.props)
project_kind() {
  case "$1" in
    *.IntegrationTests) echo integration ;;
    *.Browser.Tests) echo end-to-end ;;
    *) echo unit ;;
  esac
}

# junit_suites <folder>: one line per junit xml file: "<suite> <kind> <passed> <failed> <skipped>". The suite is the
# file name without .xml, which tools/ci/api-tests.sh names after the collection's folder and file; the kind is that
# folder (services: API, e2e: end-to-end, integration, mocks: mock). Newman writes one <testsuite> per request, under
# a <testsuites> root; a skipped test is in the skipped attribute, an error counts as a failure.
junit_suites() {
  python3 -I - "$1" <<'PY'
import os
import sys
import xml.etree.ElementTree as ET

kinds = {"services": "API", "integration": "integration", "e2e": "end-to-end", "mocks": "mock"}
folder = sys.argv[1]
for file_name in sorted(os.listdir(folder)):
    if not file_name.endswith(".xml"):
        continue
    try:
        root = ET.parse(os.path.join(folder, file_name)).getroot()
    except ET.ParseError as error:
        print("::warning::reports-pages: cannot read the junit file %s: %s" % (file_name, error), file=sys.stderr)
        continue
    tests = failures = errors = skipped = 0
    for suite in root.iter():
        if suite.tag.rsplit("}", 1)[-1] != "testsuite":
            continue
        tests += int(suite.get("tests", 0))
        failures += int(suite.get("failures", 0))
        errors += int(suite.get("errors", 0))
        skipped += int(suite.get("skipped", 0))
    suite = file_name[:-len(".xml")]
    prefix = suite.split("-", 1)[0]
    print("\t".join([suite, kinds.get(prefix, prefix), str(tests - failures - errors - skipped),
                     str(failures + errors), str(skipped)]))
PY
}

# add_row <suite> <kind> <passed> <failed> <skipped> <href>: one row of the test results table, and its counts in the
# totals. A failed count above 0 carries the word "failed", so it is not shown by colour alone (#1377).
rows=""
total_passed=0 total_failed=0 total_skipped=0
add_row() {
  local failed_cell=$4
  if [ "$4" -gt 0 ]; then failed_cell="$4 (failed)"; fi
  rows="$rows<tr><th scope=\"row\"><a href=\"$6\">$1</a></th><td>$2</td><td>$3</td><td>$failed_cell</td><td>$5</td></tr>
"
  total_passed=$((total_passed + $3))
  total_failed=$((total_failed + $4))
  total_skipped=$((total_skipped + $5))
}

if tests_run=$(download ci.yml test-results "$site/tests"); then
  for trx in "$site"/tests/*.trx; do
    [ -f "$trx" ] || continue
    name=$(basename "$trx" .trx)
    # skipped is total minus executed: VSTest counts a skipped test in neither executed nor notExecuted (#1376)
    add_row "$name" "$(project_kind "$name")" "$(counter passed "$trx")" "$(counter failed "$trx")" \
      "$(($(counter total "$trx") - $(counter executed "$trx")))" "tests/$name.html"
  done
  # shellcheck disable=SC2086 # the run's id, sha and date are three words
  tests="<li>Test results: the passed, failed and skipped tests of each .NET test project, read from its trx file. $(origin CI $tests_run)</li>"
  found=$((found + 1))
else
  echo "::warning::reports-pages: no test-results artifact in the last push runs of ci.yml on develop"
  tests="<li>Test results: not available</li>"
fi

# flow_page <run id> <head sha> <created at>: writes $site/flow/index.html, one figure per screenshot in $site/flow/,
# in the order of the step number that starts its file name (<step>-<name>.png, FlowScreenshots in the browser tests)
flow_page() {
  local figures="" shot file step name created_s
  for shot in $(cd "$site/flow" && ls -- *.png 2>/dev/null | sort -t- -k1,1n); do
    file=${shot%.png}
    step=${file%%-*}
    name=${file#*-}
    name=${name//-/ }
    figures="$figures<figure><img src=\"$shot\" alt=\"The member portal at step $step of the reserve-and-cancel flow: $name\"><figcaption>Step $step: $name</figcaption></figure>
"
  done
  created_s=$(seconds "$3") || created_s=$now
  cat > "$site/flow/index.html" <<EOF
<!DOCTYPE html>
<html lang="en">
<head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>FitLife: the reserve-and-cancel flow in the browser</title>
<style>
$(cat "$here/pages.css")
</style></head>
<body>
<main>
<h1>The reserve-and-cancel flow in the browser</h1>
<p>A made-up member the test registered logs in, books a seat on a class session the test scheduled, sees it on Mine
hold and cancels it. The screenshots are from <a href="$run_url/$1">browser-tests run $1</a> of develop commit
<a href="https://github.com/$repo/commit/$2">${2:0:7}</a>, $(stamp "$created_s") UTC. <a href="../index.html">All reports</a></p>
$flow_report$figures</main>
</body>
</html>
EOF
}

# The browser tests' own report (#1383), before the flow page, which links it too
if report_run=$(download browser-tests.yml browser-test-report "$site/browser-tests" "schedule workflow_dispatch" completed); then
  # shellcheck disable=SC2086 # the run's id, sha and date are three words
  report_origin=$(origin browser-tests $report_run)
  report="<li><a href=\"browser-tests/browser-tests.html\">Browser test report</a>: each end-to-end test the nightly browser test runs in Chromium against the compose stack, passed, failed or skipped (dotnet test's html report, and <a href=\"browser-tests/browser-tests.trx\">its trx file</a>). A failed run's report is shown too. $report_origin</li>"
  flow_report="<p>Every browser test of the newest browser-tests run on develop, passed or failed: <a href=\"../browser-tests/browser-tests.html\">the browser test report</a>. $report_origin</p>
"
  found=$((found + 1))
else
  echo "::warning::reports-pages: no browser-test-report artifact in the last completed browser-tests.yml runs on develop"
  report="<li>Browser test report: not available</li>"
  flow_report=""
fi

if flow_run=$(download browser-tests.yml browser-flow-screenshots "$site/flow" "schedule workflow_dispatch"); then
  # shellcheck disable=SC2086 # the run's id, sha and date are three words
  flow_page $flow_run
  # shellcheck disable=SC2086 # the run's id, sha and date are three words
  flow="<li><a href=\"flow/index.html\">Reserve-and-cancel flow</a>: screenshots of the portal's main flow as the member sees it, from the nightly browser test: log in, book a seat on a class session, see it on Mine hold and cancel it (Playwright). $(origin browser-tests $flow_run)</li>"
  found=$((found + 1))
else
  echo "::warning::reports-pages: no browser-flow-screenshots artifact in the last successful browser-tests.yml runs on develop"
  flow="<li>Flow screenshots: not available</li>"
fi

if newman_run=$(download api-tests.yml newman-reports "$site/newman"); then
  junit_rows=$(junit_suites "$site/newman") ||
    { echo "::warning::reports-pages: the junit files in the newman-reports artifact could not be read" >&2; junit_rows=""; }
  while IFS=$'\t' read -r name kind passed failed skipped; do
    [ -n "$name" ] || continue
    add_row "$name" "$kind" "$passed" "$failed" "$skipped" "newman/$name.html"
  done <<< "$junit_rows"
  # shellcheck disable=SC2086 # the run's id, sha and date are three words
  newman="<li>Newman collections: each request a Postman collection sends to the compose stack and each assertion on the answer, passed or failed, read from its junit file. $(origin api-tests $newman_run)</li>"
  found=$((found + 1))
else
  echo "::warning::reports-pages: no newman-reports artifact in the last push runs of api-tests.yml on develop"
  newman="<li>Newman reports: not available</li>"
fi

if [ -n "$rows" ]; then
  total_failed_cell=$total_failed
  if [ "$total_failed" -gt 0 ]; then total_failed_cell="$total_failed (failed)"; fi
  rows="$rows<tr><th scope=\"row\">Total</th><td></td><td>$total_passed</td><td>$total_failed_cell</td><td>$total_skipped</td></tr>
"
  results="<table>
<caption>Test results from develop: the newest result of every suite</caption>
<thead><tr><th scope=\"col\">Suite</th><th scope=\"col\">Kind</th><th scope=\"col\">Passed</th><th scope=\"col\">Failed</th><th scope=\"col\">Skipped</th></tr></thead>
<tbody>
$rows</tbody>
</table>"
else
  results=""
fi

if [ "$found" -eq 0 ]; then
  echo "::error::reports-pages: no report found; nothing to publish" >&2
  exit 1
fi

head=$(git -C "$here" rev-parse HEAD) # the develop commit pages-build checked out
if REPO=$repo SITE=$site GH=$gh_cmd "${STATS_PAGES:-$(dirname "$0")/stats-pages.sh}"; then
  stats="<li><a href=\"stats/index.html\">Team stats</a>: pull requests, commits, CI runs, and the delivery and flow metrics, counted from GitHub's API when this site was built from develop commit <a href=\"https://github.com/$repo/commit/$head\">${head:0:7}</a>, $(stamp "$now") UTC.</li>"
else
  echo "::warning::reports-pages: the stats page could not be written (tools/ci/stats-pages.sh failed)"
  rm -rf "$site/stats"
  stats="<li>Stats page: not available</li>"
fi

if REPO=$repo SITE=$site NOW=$(jq -nr --argjson s "$now" '$s | todate') "${TDD_PAGES:-$(dirname "$0")/tdd-pages.sh}"; then
  tdd="<li><a href=\"tdd/index.html\">TDD: red before green</a>: for each issue, its first red: commit (a failing test) and its first green: commit (the code that makes it pass), and whether the red: came first, read from the git history of develop commit <a href=\"https://github.com/$repo/commit/$head\">${head:0:7}</a> when this site was built, $(stamp "$now") UTC.</li>"
else
  echo "::warning::reports-pages: the TDD page could not be written (tools/ci/tdd-pages.sh failed)"
  rm -rf "$site/tdd"
  tdd="<li>TDD page: not available</li>"
fi

cat > "$site/index.html" <<EOF
<!DOCTYPE html>
<html lang="en">
<head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>FitLife reports from develop</title>
<style>
$(cat "$here/pages.css")
</style></head>
<body>
<main>
<h1>FitLife reports from develop</h1>
<ul>
$coverage
$tests
$flow
$report
$newman$stats
$tdd
</ul>
$results
</main>
</body>
</html>
EOF
echo "reports-pages: site written to $site/ ($found of 5 reports)"
