#!/usr/bin/env bash
# Builds the stats page of the GitHub Pages site (#1185): how the team works, from the repository's own data.
# tools/ci/reports-pages.sh calls it; .github/workflows/reports-pages.yml deploys it with the reports, at
# https://edb-sport.github.io/fitlife/stats/
# Writes $SITE/stats/index.html (inline SVG and CSS, no script, no request to another site) and $SITE/stats/data.json.
# Everything is read again from the GitHub API on each run; nothing is stored. Team-level numbers only: the page is
# public, so it holds no login and no number per person.
#
# Panels:
# - Pull requests merged per week: the last 12 weeks (Monday to Sunday, UTC), the current one included.
# - Commits per day: the commits on develop (merge commits included) per committer day, the last 28 days (UTC).
#   Both are counts in one GraphQL query (search issueCount, history totalCount; cost 1 point), not every pull
#   request and commit page by page: the workflow runs up to about 20 times an hour, and GITHUB_TOKEN's API budget
#   (1,000 an hour per repository) is shared with the pull request checks.
# - CI on develop: the completed push runs of ci.yml on develop of the last 28 days. Pass rate: passed runs ÷ runs
#   that ended in success, failure or timed_out (cancelled and skipped did not finish). Wall time: from the run's
#   start to its end, median of the passed runs.
# - Delivery (DORA) and flow: the tables of tools/ci/delivery-metrics.sh and tools/ci/flow-metrics.sh, called here.
# - Mutation score: the number (percent) in the file $MUTATION_SCORE; "not run (#385)" while there is none.
# Each chart is a figure with its title as caption and, under it, a table of every value in a <details> (#1358).
#
# Usage: REPO=<owner/name> tools/ci/stats-pages.sh   (SITE names the site folder, default site; GH names another gh;
#        NOW fixes the time, e.g. 2026-12-03T12:00:00Z; MUTATION_SCORE names the score file, default mutation-score.txt)
#        On WSL with the Windows CLI: GH=gh.exe REPO=EDB-Sport/fitlife tools/ci/stats-pages.sh
# Tests: stats-pages.test.sh
#   exit 0  page written; 1  a GitHub API read or a metrics script failed (nothing is written); 2  REPO is missing
set -euo pipefail

repo=${REPO:-}
if [ -z "$repo" ]; then
  echo "usage: REPO=<owner/name> tools/ci/stats-pages.sh" >&2
  exit 2
fi
command -v jq >/dev/null || { echo "stats-pages.sh needs jq" >&2; exit 2; }
here=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
gh=${GH:-gh}
site=${SITE:-site}
score_file=${MUTATION_SCORE:-mutation-score.txt}
now=$(jq -nr --arg now "${NOW:-}" 'if $now == "" then now | floor else $now | fromdateiso8601 end')
since=$(jq -nr --argjson now "$now" '$now - ($now % 86400) - 27 * 86400 | todate')
since_day=${since%%T*}

# Into a folder of its own first, so a failure leaves no half-written page
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

# api <path>: every page of a REST answer, one JSON document per page. tr: gh.exe on WSL ends lines with CRLF.
api() { "$gh" api --paginate "repos/$repo/$1" | tr -d '\r'; }

# One aliased field per week (w<Monday>) and per day (d<day>): its start and end second, UTC
counts=$(jq -nr --argjson now "$now" --arg repo "$repo" '
  def monday: . - ((. - 345600) % 604800); # 1970-01-05 was a Monday
  def stamp: todate;
  def alias: strftime("%Y%m%d");
  ($now | monday) as $week | ($now - ($now % 86400)) as $today
  | "query { repository(owner: \"\($repo | split("/")[0])\", name: \"\($repo | split("/")[1])\") {",
    "  ref(qualifiedName: \"refs/heads/develop\") { target { ... on Commit {",
    ( range(27; -1; -1) as $i | ($today - $i * 86400) as $d
      | "    d\($d | alias): history(since: \"\($d | stamp)\", until: \"\($d + 86399 | stamp)\") { totalCount }" ),
    "  } } } }",
    ( range(11; -1; -1) as $i | ($week - $i * 604800) as $w
      | "  w\($w | alias): search(query: \"repo:\($repo) is:pr is:merged merged:\($w | stamp)..\($w + 604799 | stamp)\", type: ISSUE, first: 0) { issueCount }" ),
    "}"')
"$gh" api graphql -f query="$counts" | tr -d '\r' >"$work/counts"
api "actions/workflows/ci.yml/runs?branch=develop&event=push&status=completed&created=%3E%3D$since_day&per_page=100" |
  jq -sc '[.[].workflow_runs[] | select(.head_branch == "develop" and .event == "push" and .status == "completed")
           | {conclusion, created_at, start: (.run_started_at // .created_at), end: .updated_at}]' >"$work/ci"
GH=$gh "$here/delivery-metrics.sh" "$repo" | tr -d '\r' >"$work/dora"
GH=$gh "$here/flow-metrics.sh" "$repo" | tr -d '\r' >"$work/flow"
score=null
if [ -f "$score_file" ]; then
  score=$(tr -d '\r%[:space:]' <"$score_file")
  jq -en --arg s "$score" '$s | tonumber' >/dev/null 2>&1 || { echo "stats-pages: $score_file holds no number" >&2; exit 1; }
fi

jq -n --argjson now "$now" --argjson score "$score" --arg repo "$repo" \
  --slurpfile counts "$work/counts" --slurpfile ci "$work/ci" \
  --rawfile dora "$work/dora" --rawfile flow "$work/flow" '
  def t: fromdateiso8601;
  def day: . - (. % 86400);
  # Monday 00:00 UTC of the week of a time; 1970-01-05 was a Monday
  def monday: . - ((. - 345600) % 604800);
  def date: todate | .[0:10];
  def alias: strftime("%Y%m%d");
  # count(key): a count of the answer; a missing one is an error, not a 0
  def count($key): if . == null then error("stats-pages: no \($key) in the GraphQL answer") else . end;
  def median: sort | length as $n
    | if $n == 0 then null elif $n % 2 == 1 then .[($n - 1) / 2] else (.[$n / 2 - 1] + .[$n / 2]) / 2 end;
  ($now | monday) as $week | ($now | day) as $today
  | ($today - 27 * 86400) as $first_day
  | [ $ci[0][] | select((.created_at | t) >= $first_day) ] as $runs
  | [ $runs[] | select(.conclusion == "success" or .conclusion == "failure" or .conclusion == "timed_out") ] as $ended
  | [ $ended[] | select(.conclusion == "success") ] as $passed
  | { generated: ($now | todate), repository: $repo,
      pull_requests_merged_per_week: [ range(11; -1; -1) as $i | ($week - $i * 604800) as $w
        | { week: ($w | date), merged: ($counts[0].data["w\($w | alias)"].issueCount | count("w\($w | alias)")) } ],
      commits_per_day: [ range(27; -1; -1) as $i | ($today - $i * 86400) as $d
        | { day: ($d | date), commits: ($counts[0].data.repository.ref.target["d\($d | alias)"].totalCount | count("d\($d | alias)")) } ],
      ci_on_develop: { since: ($first_day | date), runs: ($ended | length), passed: ($passed | length),
        pass_rate_percent: (if $ended == [] then null else ($passed | length) * 100 / ($ended | length) | round end),
        median_wall_time_seconds: ([ $passed[] | (.end | t) - (.start | t) ] | median) },
      delivery_metrics: ($dora | rtrimstr("\n") | split("\n")),
      flow_metrics: ($flow | rtrimstr("\n") | split("\n")),
      mutation_score_percent: $score }' >"$work/data.json"

jq -r '
  def esc: tostring | gsub("&"; "&amp;") | gsub("<"; "&lt;") | gsub(">"; "&gt;") | gsub("\""; "&quot;");
  def duration: if . == null then "none yet" else (. / 60 | floor) as $m
    | if $m >= 60 then "\($m / 60 | floor) h \($m % 60) min" else "\($m) min" end end;
  # bars(title; label key; value key; prefix; label header; value header): an inline SVG bar chart in a figure with the
  # title as its caption, each bar with its value as a tooltip, and under it a table of every value, one row per bar, for
  # a reader who cannot see the chart (#1358)
  def bars($title; $key; $value; $prefix; $key_header; $value_header):
    . as $items | ([ .[][$value] ] | max) as $max | ($items | length) as $n | (640 / $n | floor) as $w
    | "<figure><figcaption>\($title | esc)</figcaption>"
      + "<svg role=\"img\" aria-label=\"\($title | esc)\" viewBox=\"0 0 \($n * $w) 170\" width=\"100%\">"
      + ([ range(0; $n) as $i | $items[$i] as $it
           | (if $max == 0 then 0 else ($it[$value] * 125 / $max | round) end) as $h
           | "<g><title>\($prefix)\($it[$key]): \($it[$value])</title>"
             + "<rect x=\"\($i * $w + 2)\" y=\"\(150 - $h)\" width=\"\($w - 4)\" height=\"\($h)\" class=\"bar\"></rect>"
             + "<text x=\"\($i * $w + $w / 2)\" y=\"\(146 - $h)\" text-anchor=\"middle\">\($it[$value])</text>"
             + (if $i == 0 or $i == $n - 1 then
                  "<text x=\"\(if $i == 0 then 0 else $n * $w end)\" y=\"166\" text-anchor=\"\(if $i == 0 then "start" else "end" end)\">\($it[$key][5:])</text>" else "" end)
             + "</g>" ] | join(""))
      + "</svg>"
      + "<details><summary>The values as a table</summary><table><tr><th>\($key_header | esc)</th><th>\($value_header | esc)</th></tr>"
      + ([ $items[] | "<tr><td>\(.[$key] | esc)</td><td>\(.[$value])</td></tr>" ] | join(""))
      + "</table></details></figure>";
  # The Markdown a metrics script prints: a table becomes an HTML table, any other line a paragraph
  def markdown:
    [ .[] | select(test("^\\|---") | not) ] as $lines
    | [ $lines[] | select(startswith("|")) ] as $rows
    | (if $rows == [] then "" else
        "<table>" + ([ $rows | to_entries[] | (if .key == 0 then "th" else "td" end) as $cell
          | .value | gsub("\\\\\\|"; "\u0000") | ltrimstr("|") | rtrimstr("|") | split("|")
          | "<tr>" + ([ .[] | gsub("\u0000"; "|") | gsub("^ +| +$"; "") | "<\($cell)>\(esc)</\($cell)>" ] | join("")) + "</tr>"
        ] | join("")) + "</table>" end)
      + ([ $lines[] | select(startswith("|") | not) | select(length > 0) | "<p>\(esc)</p>" ] | join(""));
  "https://github.com/\(.repository)" as $repo_url
  | .ci_on_develop as $ci
  | "<!DOCTYPE html>
<html lang=\"en\">
<head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">
<title>FitLife team stats</title>
<style>
body { font-family: system-ui, sans-serif; max-width: 52rem; margin: 2rem auto; padding: 0 1rem; color: #1a1a1a; }
section { margin-bottom: 2rem; }
.bar { fill: #1f5fa8; }
svg text { font-size: 11px; fill: #1a1a1a; }
table { border-collapse: collapse; }
th, td { border: 1px solid #767676; padding: 0.25rem 0.5rem; text-align: left; }
figure { margin: 0; }
figcaption { font-weight: 600; margin-bottom: 0.25rem; }
details { margin-top: 0.5rem; }
a:focus, summary:focus { outline: 3px solid #1f5fa8; outline-offset: 2px; }
</style></head>
<body>
<h1>FitLife team stats</h1>
<p>How the team works, from the repository <a href=\"\($repo_url)\">\(.repository | esc)</a>, team totals only. Computed \(.generated | esc) from the GitHub API; <a href=\"data.json\">the numbers as JSON</a>. <a href=\"../index.html\">Back to the reports</a>.</p>
<section><h2>Pull requests merged per week</h2>
\(.pull_requests_merged_per_week | bars("Pull requests merged per week, the last 12 weeks"; "week"; "merged"; "Week of "; "Week of"; "Pull requests merged"))
<p>The last 12 weeks, Monday to Sunday (UTC): \([ .pull_requests_merged_per_week[].merged ] | add) merged.</p></section>
<section><h2>Commits per day on develop</h2>
\(.commits_per_day | bars("Commits per day on develop, the last 28 days"; "day"; "commits"; ""; "Day"; "Commits"))
<p>The last 28 days (UTC), merge commits included: \([ .commits_per_day[].commits ] | add) commits.</p></section>
<section><h2>CI on develop</h2>
<table><tr><th>Since \($ci.since)</th><th>Value</th></tr>
<tr><td>Pass rate (passed ÷ ended push runs of ci.yml)</td><td>\(if $ci.runs == 0 then "no runs yet" else "\($ci.pass_rate_percent)% (\($ci.passed) of \($ci.runs) runs)" end)</td></tr>
<tr><td>Wall time, median of the passed runs</td><td>\($ci.median_wall_time_seconds | duration)</td></tr></table></section>
<section><h2>Delivery (DORA)</h2>
\(.delivery_metrics | markdown)</section>
<section><h2>Flow per milestone</h2>
\(.flow_metrics | markdown)</section>
<section><h2>Mutation score</h2>
<p>\(if .mutation_score_percent == null then "not run (#385)" else "\(.mutation_score_percent)%" end)</p></section>
</body>
</html>"' "$work/data.json" >"$work/index.html"

rm -rf "$site/stats"
mkdir -p "$site/stats"
cp "$work/index.html" "$work/data.json" "$site/stats/"
echo "stats-pages: $site/stats/ written"
