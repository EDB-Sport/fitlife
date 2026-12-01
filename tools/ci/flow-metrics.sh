#!/usr/bin/env bash
# Kanban flow metrics per milestone (issue #983), the status ADR 006 promises instead of velocity and burndown,
# from the repository's issues and pull requests. Prints a Markdown table;
# .github/workflows/delivery-metrics.yml writes it to the job summary. Reads only (two GraphQL queries).
#
# Usage: tools/ci/flow-metrics.sh [<owner>/<repo>]   (default: $GITHUB_REPOSITORY)
#        On WSL with the Windows CLI: GH=gh.exe tools/ci/flow-metrics.sh EDB-Sport/fitlife
#
# What counts:
# - An issue counts when it is closed as completed, in the milestone it has now; not planned and duplicate don't.
# - A pull request belongs to an issue when a line of its description starts with Closes, Fixes, Resolves or
#   Refs and names the issue in the list after that word ("Refs #25, #179"). It counts when it merged no later
#   than the issue closed. A release pull request (a release/ branch) doesn't count.
# - Throughput: issues closed per week, over the weeks from the milestone's first close to its last (at least 1).
# - Cycle time: from the first commit (its authored date) of the issue's first pull request to the merge of its
#   last one, so an issue shipped in steps is measured whole. An issue without such a pull request has none.
#   Median and 85th percentile (nearest rank: 85 of 100 issues took that long or less).
# - Lead time: from the issue's creation to its close. Median.
# - Work in progress: the pull requests open when the script runs, drafts and Dependabot's included.
set -euo pipefail

repo=${1:-${GITHUB_REPOSITORY:-}}
if [ -z "$repo" ]; then
  echo "Usage: $0 <owner>/<repo>   (or set GITHUB_REPOSITORY)" >&2
  exit 2
fi
command -v jq >/dev/null || { echo "flow-metrics.sh needs jq" >&2; exit 2; }
gh=${GH:-gh}

# nodes <connection> <arguments> <fields>: every node of the repository's connection, as one JSON array.
# --paginate follows $endCursor and prints one document per page. tr: gh.exe on WSL ends lines with CRLF.
nodes() {
  local query="query(\$owner: String!, \$name: String!, \$endCursor: String) {
    repository(owner: \$owner, name: \$name) {
      $1(first: 100, after: \$endCursor, $2) { pageInfo { hasNextPage endCursor } nodes { $3 } } } }"
  "$gh" api graphql --paginate -f owner="${repo%%/*}" -f name="${repo#*/}" -f query="$query" | tr -d '\r' |
    jq -sc --arg of "$1" '[.[].data.repository[$of].nodes[]]'
}

issues=$(nodes issues 'states: CLOSED' 'number createdAt closedAt stateReason milestone { number title }')
prs=$(nodes pullRequests 'states: [OPEN, MERGED]' \
  'number state mergedAt headRefName body commits(first: 1) { nodes { commit { authoredDate } } }')

# Through stdin, not --argjson: the descriptions of hundreds of pull requests don't fit on a command line
printf '%s\n%s\n' "$issues" "$prs" | jq -nr '
  def t: fromdateiso8601;
  def duration: (. / 60 | floor) as $m
    | if $m >= 1440 then "\($m / 1440 | floor) d \($m % 1440 / 60 | floor) h"
      elif $m >= 60 then "\($m / 60 | floor) h \($m % 60) min"
      else "\($m) min" end;
  def median: sort | length as $n
    | if $n % 2 == 1 then .[($n - 1) / 2] else (.[$n / 2 - 1] + .[$n / 2]) / 2 end;
  def percentile($p): sort | .[((length * $p + 99) / 100 | floor) - 1];
  def plural($n; $word): "\($n) \($word)\(if $n == 1 then "" else "s" end)";
  def one_decimal: . * 10 | round / 10 | tostring | if test("[.]") then . else . + ".0" end;

  # The issue numbers a description links: only on lines that start with the keyword, outside <!-- --> hints
  def linked:
    "(?:close[sd]?|fix(?:e[sd])?|resolve[sd]?|refs?):?\\s+#[0-9]+(?:\\s*,\\s*#[0-9]+)*" as $reference
    | gsub("<!--.*?-->"; ""; "m") | gsub("\r"; "") | split("\n")
    | [ .[] | select(test("^\\s*" + $reference; "i"))
        | match($reference; "gi").string | match("[0-9]+"; "g").string ]
    | unique;

  input as $issues | input as $prs
  # By issue number: the first commit and the merge of each merged pull request that links it
  | ( reduce ($prs[]
        | select(.state == "MERGED" and (.headRefName | startswith("release/") | not))
        | {first: .commits.nodes[0].commit.authoredDate, merged: .mergedAt} as $pr
        | .body // "" | linked[] | {issue: ., pr: $pr}) as $link
        ({}; .[$link.issue] += [$link.pr]) ) as $links
  | [ $issues[]
      | select(.stateReason == "COMPLETED" or .stateReason == null)
      | (.closedAt | t) as $closed
      | [ $links[.number | tostring] // [] | .[] | select((.merged | t) <= $closed and .first != null) ] as $mine
      | { milestone, closed: $closed, lead: ($closed - (.createdAt | t)),
          cycle: (if $mine == [] then null
                  else ([ $mine[].merged | t ] | max) - ([ $mine[].first | t ] | min) end) } ] as $done
  | (if $done == [] then "No issues closed yet."
     else
       "| Milestone | Issues closed | Throughput (issues per week) | Cycle time, median | Cycle time, 85th percentile | Lead time, median |",
       "|---|---|---|---|---|---|",
       ( $done | group_by([.milestone == null, .milestone.number])[]
         | length as $n
         | ((([ .[].closed ] | max) - ([ .[].closed ] | min)) / 604800 | ceil | if . < 1 then 1 else . end) as $weeks
         | [ .[].cycle | values ] as $cycles
         | "| \(.[0].milestone.title // "No milestone" | gsub("[|]"; "\\|")) | \($n) "
           + "| \($n / $weeks | one_decimal) (\($n) in \(plural($weeks; "week"))) "
           + (if $cycles == [] then "| none yet | none yet "
              else "| \($cycles | median | duration) (\(plural($cycles | length; "issue"))) "
                + "| \($cycles | percentile(85) | duration) " end)
           + "| \([ .[].lead ] | median | duration) |" )
     end),
    "",
    "Work in progress (open pull requests now): \([ $prs[] | select(.state == "OPEN") ] | length)"
'
