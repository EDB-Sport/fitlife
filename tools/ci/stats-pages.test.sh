#!/usr/bin/env bash
# Tests for tools/ci/stats-pages.sh (issue #1185): the stats page of the GitHub Pages site, on made-up API answers
# (tools/ci/stats-pages.fixtures/, two pages each, as gh --paginate prints them) and on the recorded ones of
# delivery-metrics.fixtures and flow-metrics.fixtures, which the real delivery-metrics.sh and flow-metrics.sh read.
# A stub `gh` serves them all, so nothing reaches GitHub.
# Usage: tools/ci/stats-pages.test.sh   (exit code 0 = every case passes)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

here=$(cd "$(dirname "$0")" && pwd)
script="$here/stats-pages.sh"
failures=0
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT

# A stub gh that answers `gh api ...` from $FIXTURES; with STUB_FAIL set every call fails. Calls go to $FIXTURES/gh.log.
mkdir -p "$tmp/bin"
cat >"$tmp/bin/gh" <<'STUB'
#!/usr/bin/env bash
echo "gh $*" >> "$FIXTURES/gh.log"
[ -z "${STUB_FAIL:-}" ] || { echo "stub gh: API rate limit exceeded" >&2; exit 1; }
[ "$1" = api ] || { echo "stub gh: not an api read: $*" >&2; exit 1; }
case $* in
  *mutation*) echo "stub gh: a mutation" >&2; exit 1 ;;
  *'history('*) cat "$FIXTURES/counts.json"; exit ;;
  *'pullRequests('*) cat "$FIXTURES/pull-requests.json"; exit ;;
  *'issues('*) cat "$FIXTURES/issues.json"; exit ;;
esac
for arg in "$@"; do case $arg in repos/*) path=${arg%%\?*} ;; esac; done
case ${path:-} in
  */actions/workflows/*/runs) cat "$FIXTURES/$(basename "$(dirname "$path")")-runs.json" ;;
  */actions/runs/*/jobs) id=$(basename "$(dirname "$path")"); cat "$FIXTURES/run-$id-jobs.json" 2>/dev/null || echo '{"jobs":[]}' ;;
  *) echo "stub gh: no fixture for $*" >&2; exit 1 ;;
esac
STUB
chmod +x "$tmp/bin/gh"

# The fixtures of this script and of the two it calls, in one folder
fixtures=$tmp/fixtures && mkdir -p "$fixtures"
cp "$here"/stats-pages.fixtures/*.json "$here"/delivery-metrics.fixtures/*.json "$here"/flow-metrics.fixtures/*.json "$fixtures/"

site=$tmp/site
page=$site/stats/index.html
data=$site/stats/data.json
run() { # run [env...]: runs the script on $fixtures into $site; sets out and status
  rm -rf "$site" "$fixtures/gh.log"
  out=$(cd "$tmp" && env -u GH -u MUTATION_SCORE FIXTURES="$fixtures" PATH="$tmp/bin:$PATH" REPO=o/r SITE="$site" \
    NOW=2026-12-03T12:00:00Z "$@" "$script" 2>&1)
  status=$?
}
test_report_captured() { test_report_tail out "${out-}"; }
json() { jq -e "$1" "$data" >/dev/null 2>&1; }          # json <filter>: data.json makes the filter true
html() { grep -qF -- "$1" "$page" 2>/dev/null; }      # html <text>: the page contains the text
# panel <heading>: one section of the page, from its <h2> to its </section> (#1362)
panel() { sed -n "/<h2>$1<\/h2>/,/<\/section>/p" "$page" 2>/dev/null; }
panel_says() { panel "$1" | grep -qF -- "$2"; }        # panel_says <heading> <text>: that section holds the text
under_table() { panel "$1" | sed -n '/<\/table>/,$p' | grep -qF -- "$2"; } # under_table <heading> <text>: after its table
panel_has_no_issue() { ! panel "$1" | grep -qE '#[0-9]+'; } # panel_has_no_issue <heading>: no issue number in it

# 1. The fixed fixture (NOW is Thursday 3 December 2026; its week starts Monday 30 November)
run
expect "fixture: the script succeeds" [ "$status" -eq 0 ]
expect "fixture: it writes stats/index.html" test -s "$page"
expect "fixture: it writes stats/data.json" test -s "$data"
expect "PRs: 12 weeks, the newest the week of 30 November" json '.pull_requests_merged_per_week | length == 12 and (last.week == "2026-11-30")'
expect "PRs: each week's count is the search's issueCount (2 in the week of 30 November, 1 in that of 16 November)" \
  json '[.pull_requests_merged_per_week[] | select(.merged > 0) | [.week, .merged]] == [["2026-11-16", 1], ["2026-11-30", 2]]'
expect "PRs: a week counts the merged pull requests from Monday 00:00 to Sunday 23:59:59 UTC" \
  grep -qF 'w20261130: search(query: "repo:o/r is:pr is:merged merged:2026-11-30T00:00:00Z..2026-12-06T23:59:59Z", type: ISSUE, first: 0) { issueCount }' "$fixtures/gh.log"
expect "PRs: the oldest week is that of 14 September" grep -qF 'merged:2026-09-14T00:00:00Z..2026-09-20T23:59:59Z' "$fixtures/gh.log"
expect "an empty week: the week of 23 November has 0 merged" \
  json '.pull_requests_merged_per_week[] | select(.week == "2026-11-23") | .merged == 0'
expect "an empty week: its bar is drawn, with the value 0" html '<title>Week of 2026-11-23: 0</title>'
expect "commits: 28 days, the newest today" json '.commits_per_day | length == 28 and (last.day == "2026-12-03")'
expect "commits: each day's count is the history's totalCount (4 on 10 November, 1, 0 and 3 from 1 December)" \
  json '[.commits_per_day[] | select(.day >= "2026-12-01" or .commits > 0) | .commits] == [4, 1, 0, 3]'
expect "commits: a day counts the commits on develop from 00:00 to 23:59:59 UTC" \
  grep -qF 'd20261203: history(since: "2026-12-03T00:00:00Z", until: "2026-12-03T23:59:59Z") { totalCount }' "$fixtures/gh.log"
expect "commits: the history is that of develop" grep -qF 'ref(qualifiedName: "refs/heads/develop")' "$fixtures/gh.log"
expect "CI: 3 of 4 ended runs passed (cancelled doesn't count, October is before the 28 days)" \
  json '.ci_on_develop | .runs == 4 and .passed == 3 and .pass_rate_percent == 75'
expect "CI: the median wall time of the passed runs is 20 min (10, 20, 30)" json '.ci_on_develop.median_wall_time_seconds == 1200'
expect "CI: the page shows the pass rate and wall time" html '75% (3 of 4 runs)'
expect "CI: it asks for completed push runs of ci.yml on develop" \
  grep -qE 'repos/o/r/actions/workflows/ci.yml/runs\?.*branch=develop.*event=push.*status=completed' "$fixtures/gh.log"
expect "DORA: the table comes from delivery-metrics.sh" \
  html '<tr><td>Deployment frequency</td><td>1 deployment in 1 week (1.0 per week)</td></tr>'
expect "flow: the table comes from flow-metrics.sh" \
  html '<tr><td>v0.1.0 Foundation</td><td>3</td><td>3.0 (3 in 1 week)</td><td>19 h 49 min (2 issues)</td><td>21 h 44 min</td><td>22 h 37 min</td></tr>'
expect "flow: the line under the table is on the page" html 'Work in progress (open pull requests now): 5'
# Under each of the two tables, one sentence on what it tells and what is counted, from the scripts' headers (#1362)
expect "DORA: under the table, one sentence on what it tells and what is counted" \
  under_table "Delivery (DORA)" 'How often the team deploys and how quickly and reliably: deployment frequency, lead time, change failure rate and time to restore, counted from the release runs (each a push to main) and the deploy runs that ended in success, failure or timed out.'
expect "flow: under the table, one sentence on what it tells and what is counted" \
  under_table "Flow per milestone" 'How issues move through each milestone: throughput, cycle time, lead time and work in progress, counted from the issues closed as completed in their current milestone and the pull requests that name them with Closes, Fixes, Resolves or Refs.'
expect "mutation score: no score file, so the panel says mutation testing is switched off" \
  panel_says "Mutation score" 'mutation testing is switched off in this project'
expect "mutation score: the panel names no issue number" panel_has_no_issue "Mutation score"
expect "mutation score: data.json has none" json '.mutation_score_percent == null'
expect "the charts are inline SVG" html '<svg'
# Phone (#1359). An SVG scales its text with its width: text of f units in a viewBox W wide shows at f × width ÷ W px. The
# chart is the page's width less the body's padding (1rem each side, pages.css): 328 px on a 360 px wide screen. pages.css
# sets the chart text size, and a larger one up to its @media (max-width) breakpoint; both must give at least 12 px.
svgs() { grep -oE '<svg [^>]*>.*</svg>' "$page"; }                   # svgs: each chart's SVG, one per line
xlabels() { svgs | awk '{ print gsub(/class="x"/, "") }'; }          # xlabels: the number of x labels of each chart
min_px() { # min_px: the smallest chart text in px, on a screen from 360 px wide up
  local css default phone breakpoint
  css=$(cat "$here/pages.css")
  default=$(printf '%s\n' "$css" | sed -nE 's/^svg text \{.*font-size: ([0-9]+)px.*/\1/p')
  phone=$(printf '%s\n' "$css" | sed -nE 's/^@media \(max-width: ([0-9]+)rem\) \{ svg text \{ font-size: ([0-9]+)px.*/\2/p')
  breakpoint=$(printf '%s\n' "$css" | sed -nE 's/^@media \(max-width: ([0-9]+)rem\) \{ svg text \{.*/\1/p')
  svgs | sed -E 's/.*viewBox="0 0 ([0-9]+) .*/\1/' | awk -v d="${default:-0}" -v p="${phone:-0}" -v b="${breakpoint:-0}" '
    { w = $1
      phone_px = (p > 0 ? p : d) * (360 - 32) / w                  # the narrowest screen, 360 px
      wide_px = d * (b > 0 ? b * 16 + 1 - 32 : 360 - 32) / w       # the narrowest screen past the breakpoint
      m = phone_px < wide_px ? phone_px : wide_px; if (NR == 1 || m < min) min = m }
    END { printf "%.1f\n", min }'
}
expect "phone: each chart has more than two x labels ($(xlabels | tr '\n' ' '))" \
  bash -c '[ -n "$1" ] && ! printf "%s\n" "$1" | grep -qvE "^([3-9]|[1-9][0-9])$"' _ "$(xlabels)"
expect "phone: the commits chart labels every 7th day, today included" \
  bash -c 'svg=$(grep -oE "<svg [^>]*>.*</svg>" "$1" | grep "Commits per day"); for d in 11-12 11-19 11-26 12-03; do
    printf "%s" "$svg" | grep -qE "class=\"x\"[^>]*>$d<" || exit 1; done' _ "$page"
expect "phone: the PR chart labels every 2nd week, the newest included" \
  bash -c 'svg=$(grep -oE "<svg [^>]*>.*</svg>" "$1" | grep "Pull requests merged"); for w in 09-21 10-05 10-19 11-02 11-16 11-30; do
    printf "%s" "$svg" | grep -qE "class=\"x\"[^>]*>$w<" || exit 1; done' _ "$page"
expect "phone: the chart text is at least 12 px on a screen 360 px wide or wider (smallest $(min_px) px)" \
  awk -v m="$(min_px)" 'BEGIN { exit !(m >= 12) }'
# The commits chart's 28 bars are 11 px wide on a phone, too narrow for a value of 12 px over each: there the values are
# hidden, and each stays in its bar's tooltip and in the table under the chart
expect "phone: the commits chart is dense, the PR chart is not" \
  bash -c 'grep -oE "<svg [^>]*>" "$1" | grep "Commits per day" | grep -q "class=\"dense\"" &&
    ! grep -oE "<svg [^>]*>" "$1" | grep "Pull requests merged" | grep -q "dense"' _ "$page"
expect "phone: a dense chart hides its values over the bars below the breakpoint" \
  grep -qE '^@media \(max-width: [0-9]+rem\) \{ svg text \{ font-size: [0-9]+px; \} \.dense \.value \{ display: none; \} \}$' "$here/pages.css"
expect "phone: each value over a bar is marked as one" [ "$(grep -o 'class="value"' "$page" | wc -l | tr -d ' ')" -eq 40 ]
# Each chart's values as a table (#1358): the rows are built here from the bars' own titles, so the table must have one row
# per bar, with the bar's label and value, in the bar's order
bar_rows() { # bar_rows <title pattern>: the bars whose <title> matches, as the table rows they should have
  grep -oE "<title>$1</title>" "$page" | sed -E 's#<title>(Week of )?([0-9-]+): ([0-9]+)</title>#<tr><td>\2</td><td>\3</td></tr>#' | tr -d '\n'
}
pr_rows=$(bar_rows 'Week of [0-9-]+: [0-9]+')
day_rows=$(bar_rows '[0-9]{4}-[0-9]{2}-[0-9]{2}: [0-9]+')
count() { grep -o -- "$1" "$page" | wc -l | tr -d ' '; } # count <text>: how often the page holds it
expect "tables: the PR chart has 12 bars to compare" [ "$(grep -o '<title>Week of ' "$page" | wc -l | tr -d ' ')" -eq 12 ]
expect "tables: the commits chart has 28 bars to compare" [ "$(printf '%s' "$day_rows" | grep -o '<tr>' | wc -l | tr -d ' ')" -eq 28 ]
expect "tables: each chart is in a figure" [ "$(count '<figure>')" -eq 2 ]
expect "tables: each figure has a caption" [ "$(count '<figcaption>')" -eq 2 ]
expect "tables: the PR chart's caption names it" html '<figcaption>Pull requests merged per week, the last 12 weeks</figcaption>'
expect "tables: the commits chart's caption names it" html '<figcaption>Commits per day on develop, the last 28 days</figcaption>'
expect "tables: each chart has a details with its values" [ "$(count '<details><summary>The values as a table</summary>')" -eq 2 ]
expect "tables: the PR table has one row per week, with the bar's value" \
  html "<tr><th scope=\"col\">Week of</th><th scope=\"col\">Pull requests merged</th></tr>$pr_rows</table></details></figure>"
expect "tables: the commits table has one row per day, with the bar's value" \
  html "<tr><th scope=\"col\">Day</th><th scope=\"col\">Commits</th></tr>$day_rows</table></details></figure>"
expect "tables: the week of 30 November is a row with its 2 merged" html '<tr><td>2026-11-30</td><td>2</td></tr>'
expect "no external requests: every http URL on the page is a link to the repository" \
  bash -c '! grep -oE "https?://[^\"<> ]*" "$1" | grep -vE "^https://github\.com/o/r([/\"]|$)"' _ "$page"
expect "no script and no stylesheet from elsewhere" bash -c '! grep -qiE "<script|<link " "$1"' _ "$page"
expect "the page links back to the reports" html 'href="../index.html"'
expect "the page has one h1" bash -c '[ "$(grep -o "<h1" "$1" | wc -l)" -eq 1 ]' _ "$page"
# Page structure (#1360): one main landmark, a viewport meta, the shared stylesheet, captions and column scopes
style_of() { awk '/^<style>$/ { inside = 1; next } /^<\/style>/ { inside = 0 } inside' "$1"; } # style_of <page>: its stylesheet
expect "structure: the content is in one <main>" bash -c '[ "$(grep -o "<main>" "$1" | wc -l)" -eq 1 ] && [ "$(grep -o "</main>" "$1" | wc -l)" -eq 1 ]' _ "$page"
expect "structure: the page has a viewport meta" html '<meta name="viewport" content="width=device-width, initial-scale=1">'
expect "structure: the stylesheet is tools/ci/pages.css, the same as the index page's" \
  bash -c '[ -s "$2" ] && [ "$(cat "$2")" = "$3" ]' _ "$page" "$here/pages.css" "$(style_of "$page")"
expect "structure: every link shows focus with :focus-visible" html 'a:focus-visible'
expect "structure: the DORA table has a caption and column headers with scope" \
  html '<table><caption>Delivery (DORA)</caption><tr><th scope="col">Metric</th><th scope="col">Value</th></tr>'
expect "structure: the flow table has a caption and column headers with scope" \
  html '<table><caption>Flow per milestone</caption><tr><th scope="col">Milestone</th><th scope="col">Issues closed</th>'
# Captions on every table (#1374): the two chart tables and the CI table, so the Pages accessibility check passes
expect "structure: the PR chart's table has the chart's title as caption and column headers with scope" \
  html '<table><caption>Pull requests merged per week, the last 12 weeks</caption><tr><th scope="col">Week of</th><th scope="col">Pull requests merged</th></tr>'
expect "structure: the commits chart's table has the chart's title as caption and column headers with scope" \
  html '<table><caption>Commits per day on develop, the last 28 days</caption><tr><th scope="col">Day</th><th scope="col">Commits</th></tr>'
expect "structure: the CI table has a caption and column headers with scope" \
  html '<table><caption>CI on develop</caption><tr><th scope="col">Since '
expect "structure: every table has a caption" bash -c '[ "$(grep -o "<table>" "$1" | wc -l)" -eq "$(grep -o "<table><caption>" "$1" | wc -l)" ]' _ "$page"
expect "accessibility: tools/ci/pages-a11y.sh finds nothing on the page" "$here/pages-a11y.sh" "$page"
expect "no per-person data: no login in data.json" bash -c '! grep -qiE "login|author|user" "$1"' _ "$data"

# 2. A mutation score file (written by a later mutation run, #385)
echo "71.4" >"$tmp/score"
run MUTATION_SCORE="$tmp/score"
expect "mutation score: the file's score is shown" html '71.4%'
expect "mutation score: data.json has it" json '.mutation_score_percent == 71.4'

# 3. The GitHub API fails: exit non-zero, and no half-written page is left
run STUB_FAIL=1
expect "API failing: the script fails" [ "$status" -ne 0 ]
expect "API failing: no stats folder is left" bash -c '! test -e "$1"' _ "$site/stats"

# 4. Without a repository it stops with the usage
run REPO=
expect "no REPO: exit code 2" [ "$status" -eq 2 ]

exit "$failures"
