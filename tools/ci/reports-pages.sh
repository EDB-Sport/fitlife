#!/usr/bin/env bash
# Builds the GitHub Pages site of the develop reports (#771); .github/workflows/reports-pages.yml deploys it.
# It downloads the newest coverage report (artifact coverage-report of ci.yml) and the newest Newman htmlextra reports
# (artifact newman-reports of api-tests.yml) from completed push runs on develop, and writes an index.html that links
# to each. The test results of ci.yml (artifact test-results, a trx and an html file per test project, #1376) get a page,
# tests/index.html, that lists each test project with its passed, failed and skipped tests from its trx file and links
# to its html file. A run without the artifact (cancelled, expired) is skipped for the run before it, up to 5 runs back.
# A missing report is a warning and is named on the index page; with no report at all the script fails, so an empty
# site is never deployed. Then it writes the stats page into stats/ (tools/ci/stats-pages.sh, #1185) and links it; a
# stats page that fails is a warning too, named on the index page, and the reports are still deployed. The index page has
# one <main>, a viewport meta and tools/ci/pages.css, the stats page's stylesheet (#1360).
# Usage: REPO=<owner/name> tools/ci/reports-pages.sh   (SITE names the output folder, default site; GH names another
#        gh; STATS_PAGES another stats script). Tests: reports-pages.test.sh
#   exit 0  site written; 1  no report found (gh failing included); 2  REPO is missing
set -uo pipefail

gh_cmd=${GH:-gh}
here=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
repo=${REPO:-}
site=${SITE:-site}
if [ -z "$repo" ]; then
  echo "usage: REPO=<owner/name> tools/ci/reports-pages.sh" >&2
  exit 2
fi

# download <workflow file> <artifact> <folder>: prints the run id the artifact came from; non-zero when none has it
download() {
  local runs id
  runs=$("$gh_cmd" run list -R "$repo" -w "$1" -b develop -e push -s completed -L 5 --json databaseId --jq '.[].databaseId') ||
    { echo "::warning::reports-pages: could not list the runs of $1" >&2; return 1; }
  for id in $runs; do
    rm -rf "$3"
    if "$gh_cmd" run download "$id" -R "$repo" -n "$2" -D "$3" >/dev/null 2>&1; then
      echo "$id"
      return 0
    fi
  done
  rm -rf "$3"
  return 1
}

rm -rf "$site"
mkdir -p "$site"
found=0
run_url="https://github.com/$repo/actions/runs"

if coverage_run=$(download ci.yml coverage-report "$site/coverage"); then
  coverage="<li><a href=\"coverage/index.html\">Coverage report</a> (ReportGenerator, <a href=\"$run_url/$coverage_run\">CI run $coverage_run</a>)</li>"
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

# results_page <run>: writes $site/tests/index.html, one row per test project of the trx files in $site/tests/
# (skipped: total minus executed, as VSTest counts a skipped test in neither executed nor notExecuted)
results_page() {
  local rows="" trx name
  for trx in "$site"/tests/*.trx; do
    [ -f "$trx" ] || continue
    name=$(basename "$trx" .trx)
    rows="$rows<tr><th scope=\"row\"><a href=\"$name.html\">$name</a></th><td>$(counter passed "$trx")</td><td>$(counter failed "$trx")</td><td>$(($(counter total "$trx") - $(counter executed "$trx")))</td></tr>
"
  done
  cat > "$site/tests/index.html" <<EOF
<!DOCTYPE html>
<html lang="en">
<head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>FitLife test results from develop</title>
<style>
$(cat "$here/pages.css")
</style></head>
<body>
<main>
<h1>FitLife test results from develop</h1>
<p>The .NET tests of <a href="$run_url/$1">CI run $1</a>, per test project. Each project's page lists its tests by name. <a href="../index.html">All reports</a></p>
<table>
<caption>Tests per test project</caption>
<thead><tr><th scope="col">Test project</th><th scope="col">Passed</th><th scope="col">Failed</th><th scope="col">Skipped</th></tr></thead>
<tbody>
$rows</tbody>
</table>
</main>
</body>
</html>
EOF
}

if tests_run=$(download ci.yml test-results "$site/tests"); then
  results_page "$tests_run"
  tests="<li><a href=\"tests/index.html\">Test results</a> (passed, failed and skipped per test project, <a href=\"$run_url/$tests_run\">CI run $tests_run</a>)</li>"
  found=$((found + 1))
else
  echo "::warning::reports-pages: no test-results artifact in the last push runs of ci.yml on develop"
  tests="<li>Test results: not available</li>"
fi

if newman_run=$(download api-tests.yml newman-reports "$site/newman"); then
  newman=""
  for report in "$site"/newman/*.html; do
    [ -f "$report" ] || continue
    name=$(basename "$report")
    newman="$newman<li><a href=\"newman/$name\">Newman report ${name%.html}</a> (htmlextra, <a href=\"$run_url/$newman_run\">api-tests run $newman_run</a>)</li>
"
  done
  found=$((found + 1))
else
  echo "::warning::reports-pages: no newman-reports artifact in the last push runs of api-tests.yml on develop"
  newman="<li>Newman reports: not available</li>"
fi

if [ "$found" -eq 0 ]; then
  echo "::error::reports-pages: no report found; nothing to publish" >&2
  exit 1
fi

if REPO=$repo SITE=$site GH=$gh_cmd "${STATS_PAGES:-$(dirname "$0")/stats-pages.sh}"; then
  stats="<li><a href=\"stats/index.html\">Team stats</a> (pull requests, commits, CI, delivery and flow)</li>"
else
  echo "::warning::reports-pages: the stats page could not be written (tools/ci/stats-pages.sh failed)"
  rm -rf "$site/stats"
  stats="<li>Stats page: not available</li>"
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
$newman$stats
</ul>
</main>
</body>
</html>
EOF
echo "reports-pages: site written to $site/ ($found of 3 reports)"
