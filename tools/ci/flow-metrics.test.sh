#!/usr/bin/env bash
# Tests for tools/ci/flow-metrics.sh (issue #983): throughput, cycle time, lead time and work in progress per
# milestone, on recorded API answers (tools/ci/flow-metrics.fixtures/, issues #6, #12 and #146 of v0.1.0 and their
# PRs, recorded 2026-12-01, the PR bodies cut before "What changed and why") and on made-up ones. A stub `gh`
# serves the fixtures, so nothing reaches GitHub.
# Usage: tools/ci/flow-metrics.test.sh   (exit code 0 = every case passes)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

here=$(cd "$(dirname "$0")" && pwd)
script="$here/flow-metrics.sh"
root="$here/../.."
workflow="$root/.github/workflows/delivery-metrics.yml"
failures=0
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT

check() { # check <description> <command...>
  if "${@:2}"; then echo "PASS  $1"; else echo "FAIL  $1"; test_report_got "${@:2}"; test_report_tail out "${out-}"; failures=$((failures + 1)); fi
}
has() { grep -qF -- "$1" <<<"$out"; } # has <text>: the last run's output contains the text
lacks() { ! has "$1"; }

# A stub gh that answers the two `gh api graphql` queries from the files in $FIXTURES, and nothing else: a REST
# call or a mutation fails the run
mkdir -p "$tmp/bin"
cat >"$tmp/bin/gh" <<'STUB'
#!/usr/bin/env bash
[ "$1 $2" = "api graphql" ] || { echo "stub gh: not a GraphQL read: $*" >&2; exit 1; }
case $* in
  *mutation*) echo "stub gh: a mutation" >&2; exit 1 ;;
  *'pullRequests('*) cat "$FIXTURES/pull-requests.json" ;;
  *'issues('*) cat "$FIXTURES/issues.json" ;;
  *) echo "stub gh: no fixture for $*" >&2; exit 1 ;;
esac
STUB
chmod +x "$tmp/bin/gh"

run() { # run <fixtures dir> [args...]: sets out and status
  out=$(env -u GH FIXTURES="$1" PATH="$tmp/bin:$PATH" "$script" "${@:2}" 2>&1)
  status=$?
}

# 1. Recorded: #6 shipped in two PRs (#40 says Refs, #97 Closes), #12 in one (#59; #123 says Refs after the close),
#    #146 was closed without a PR
run "$here/flow-metrics.fixtures" EDB-Sport/fitlife
check "recorded: the script succeeds" [ "$status" -eq 0 ]
check "recorded: the summary is a Markdown table" \
  has "| Milestone | Issues closed | Throughput (issues per week) | Cycle time, median | Cycle time, 85th percentile | Lead time, median |"
# Throughput: 3 issues, closed within the same week.
# Cycle time: #6 from #40's first commit 23 Nov 10:54:20 to #97's merge 24 Nov 08:38:50 = 21 h 44 min;
#   #12 from 23 Nov 14:48:47 to 24 Nov 08:43:39 = 17 h 54 min; #146 has none. Median 19 h 49 min, 85th 21 h 44 min.
# Lead time: #6 22 h 53 min, #12 22 h 37 min, #146 10 min. Median 22 h 37 min.
check "recorded: one row for the milestone, with all four numbers" \
  has "| v0.1.0 Foundation | 3 | 3.0 (3 in 1 week) | 19 h 49 min (2 issues) | 21 h 44 min | 22 h 37 min |"
check "recorded: work in progress is the 5 open pull requests" has "Work in progress (open pull requests now): 5"

# 2. Made up, two pages of each answer (gh --paginate prints one document per page)
made=$tmp/made && mkdir -p "$made"
page() { # page <issues|pullRequests> <node,...>
  jq -n --arg of "$1" --argjson nodes "[$2]" '{data: {repository: {($of): {pageInfo: {}, nodes: $nodes}}}}'
}
issue() { # issue <number> <created> <closed> [<milestone number> <title>] [state reason]
  jq -n --argjson n "$1" --arg created "$2" --arg closed "$3" --arg m "${4:-}" --arg title "${5:-}" --arg reason "${6:-COMPLETED}" \
    '{number: $n, createdAt: $created, closedAt: $closed, stateReason: $reason,
      milestone: (if $m == "" then null else {number: ($m | tonumber), title: $title} end)}'
}
pr() { # pr <number> <first commit> <merged, or "" for open> <body> [head branch]
  jq -n --argjson n "$1" --arg first "$2" --arg merged "$3" --arg body "$4" --arg head "${5:-feature/x}" \
    '{number: $n, state: (if $merged == "" then "OPEN" else "MERGED" end),
      mergedAt: (if $merged == "" then null else $merged end), headRefName: $head, body: $body,
      commits: {nodes: [{commit: {authoredDate: $first}}]}}'
}
{
  page issues "$(issue 1 2027-01-01T00:00:00Z 2027-01-02T00:00:00Z 2 'v2 Second'),
    $(issue 2 2027-01-01T00:00:00Z 2027-01-11T00:00:00Z 2 'v2 Second'),
    $(issue 3 2027-01-01T00:00:00Z 2027-01-30T00:00:00Z 2 'v2 Second' NOT_PLANNED)"
  page issues "$(issue 4 2027-01-01T00:00:00Z 2027-01-01T05:00:00Z 1 'v1 First | draft'),
    $(issue 5 2027-01-01T00:00:00Z 2027-01-01T00:30:00Z)"
} >"$made/issues.json"
{
  # One PR closes #1 and #2 in one list; #2's later Refs line is its own
  page pullRequests "$(pr 11 2027-01-01T10:00:00Z 2027-01-01T20:00:00Z $'Closes #1, #2\r\n\r\ntext'),
    $(pr 12 2027-01-03T00:00:00Z 2027-01-05T10:00:00Z $'<!--\nCloses #1\n-->\nRefs #2'),
    $(pr 13 2026-12-01T00:00:00Z 2027-01-01T04:00:00Z 'Refs #4' release/1.0.0)"
  # #14 only mentions #4 and #5 inside a sentence or after the reference; neither counts
  page pullRequests "$(pr 14 2026-12-01T00:00:00Z 2027-01-01T00:10:00Z $'Closes #99 (like #4)\nThis is not what closes #5.'),
    $(pr 15 2027-01-01T00:00:00Z '' 'Closes #4')"
} >"$made/pull-requests.json"
run "$made" EDB-Sport/fitlife
check "made up: the script succeeds" [ "$status" -eq 0 ]
# #1 closed 2 Jan with #11: 10 h. #2 closed 11 Jan with #11 and #12: from 1 Jan 10:00 to 5 Jan 10:00 = 4 days.
check "made up: pages are joined, a list and a later Refs count, an issue not planned doesn't" \
  has "| v2 Second | 2 | 1.0 (2 in 2 weeks) | 2 d 5 h (2 issues) | 4 d 0 h | 5 d 12 h |"
check "made up: a release PR, an open PR and a mention in a sentence give no cycle time; a | in a title is escaped" \
  has '| v1 First \| draft | 1 | 1.0 (1 in 1 week) | none yet | none yet | 5 h 0 min |'
check "made up: issues without a milestone have their own row" \
  has "| No milestone | 1 | 1.0 (1 in 1 week) | none yet | none yet | 30 min |"
check "made up: the milestones come in their order, without one last" \
  [ "$(grep -oE '^\| (v1|v2|No) ' <<<"$out" | tr -d '| \n')" = "v1v2No" ]
check "made up: work in progress is the 1 open pull request" has "Work in progress (open pull requests now): 1"

# 3. The 85th percentile is the nearest rank: of 7 cycle times of 1 to 7 hours it is the 6th
rank=$tmp/rank && mkdir -p "$rank"
issues='' && prs=''
for i in 7 3 1 6 2 5 4; do
  issues+="${issues:+,}$(issue "$i" 2027-01-01T00:00:00Z 2027-01-02T00:00:00Z 1 v1)"
  prs+="${prs:+,}$(pr "$((i + 100))" 2027-01-01T00:00:00Z "2027-01-01T0$i:00:00Z" "Closes #$i")"
done
page issues "$issues" >"$rank/issues.json" && page pullRequests "$prs" >"$rank/pull-requests.json"
run "$rank" EDB-Sport/fitlife
check "percentile: median 4 h, 85th percentile 6 h" has "| 4 h 0 min (7 issues) | 6 h 0 min |"

# 4. Nothing closed yet: the summary says so instead of failing
empty=$tmp/empty && mkdir -p "$empty"
page issues '' >"$empty/issues.json" && page pullRequests '' >"$empty/pull-requests.json"
run "$empty" EDB-Sport/fitlife
check "nothing closed: the script succeeds" [ "$status" -eq 0 ]
check "nothing closed: it says so" has "No issues closed yet."
check "nothing closed: no table" lacks "| Milestone |"
check "nothing closed: work in progress is 0" has "Work in progress (open pull requests now): 0"

# 5. A failing API call fails the script, without a table of half the numbers
run "$tmp/no-such-fixtures" EDB-Sport/fitlife
check "API error: the script fails" [ "$status" -ne 0 ]
check "API error: no table" lacks "| Milestone |"

# 6. Without a repository it stops with the usage
out=$(env -u GITHUB_REPOSITORY PATH="$tmp/bin:$PATH" "$script" 2>&1); status=$?
check "no repository: exit code 2" [ "$status" -eq 2 ]
check "no repository: it prints the usage" has "Usage:"

# 7. The workflow: the flow table after the DORA table, with read permissions only
check "the workflow's permissions are the four reads" \
  [ "$(awk '/^permissions:/ { on = 1; next } /^[^ ]/ { on = 0 } on && NF { sub(/^ +/, ""); print }' "$workflow" | sort | tr '\n' ';')" \
  = "actions: read;contents: read;issues: read;pull-requests: read;" ]
check "the workflow writes the flow table to the job summary" \
  grep -qF 'tools/ci/flow-metrics.sh "$GITHUB_REPOSITORY" >> "$GITHUB_STEP_SUMMARY"' "$workflow"
check "the flow table comes after the DORA table" \
  [ "$(grep -oE 'tools/ci/(delivery|flow)-metrics\.sh "\$GITHUB_REPOSITORY"' "$workflow" | grep -oE '(delivery|flow)' | tr '\n' ';')" = "delivery;flow;" ]

exit "$failures"
