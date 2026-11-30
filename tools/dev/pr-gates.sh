#!/usr/bin/env bash
# pr-gates.sh: which open PR gates the most waiting issues, so a reviewer can choose what to review first (#692).
# An edge is a "#n" inside an open issue's "## Start when" section: that issue waits on #n (the convention is in
# AGENTS.md, "Issues"). For each open PR, N = the open issues that wait, transitively, on the issues it closes.
# Prints one TSV line per open PR, highest N first:  <pr> <N> <closes> <title>
# A PR that closes no issue prints an empty closes column and gates 0.
# Usage: tools/dev/pr-gates.sh
# Cost: two list calls. Tests: tools/dev/pr-gates.test.sh. PR_GATES_ISSUES / PR_GATES_PRS name fixture
# JSON files instead of calling gh (no network). GH names the GitHub CLI (default: gh, then gh.exe). Needs jq.
set -euo pipefail

REPO=EDB-Sport/fitlife
gh_cmd=${GH:-gh}
command -v "$gh_cmd" >/dev/null 2>&1 || gh_cmd=gh.exe
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT

if [ -n "${PR_GATES_ISSUES:-}" ]; then cp "$PR_GATES_ISSUES" "$tmp/issues.json"
else "$gh_cmd" issue list -R "$REPO" --state open --limit 500 --json number,body > "$tmp/issues.json"; fi
if [ -n "${PR_GATES_PRS:-}" ]; then cp "$PR_GATES_PRS" "$tmp/prs.json"
else "$gh_cmd" pr list -R "$REPO" --state open --limit 200 --json number,title,closingIssuesReferences > "$tmp/prs.json"; fi

# "<issue>\t<body line>" for every line of every open issue body.
jq -r '.[] | .number as $n | ((.body // "") | gsub("\r"; "") | split("\n")[]) | "\($n)\t\(.)"' \
  "$tmp/issues.json" > "$tmp/lines.tsv"
# "<pr>\t<closes, comma-separated>\t<title>"
jq -r '.[] | "\(.number)\t\([.closingIssuesReferences[]?.number] | map(tostring) | join(","))\t\(.title | gsub("[\t\r\n]"; " "))"' \
  "$tmp/prs.json" > "$tmp/prs.tsv"

awk -F'\t' '
  FNR == NR {
    n = $1; line = substr($0, length($1) + 2)
    if (line ~ /^## /) { insec[n] = (line ~ /^## Start when/) ; next }
    if (!insec[n]) next
    while (match(line, /#[0-9]+/)) {
      dep = substr(line, RSTART + 1, RLENGTH - 1); line = substr(line, RSTART + RLENGTH)
      key = dep SUBSEP n
      if (!(key in seen)) { seen[key] = 1; kids[dep] = kids[dep] " " n }
    }
    next
  }
  {
    split("", visited); split("", queue); head = 1; tail = 0; count = 0
    m = split($2, roots, ",")
    for (i = 1; i <= m; i++) if (roots[i] != "") { visited[roots[i]] = 1; queue[++tail] = roots[i] }
    while (head <= tail) {
      cur = queue[head++]
      k = split(kids[cur], ks, " ")
      for (j = 1; j <= k; j++) if (!(ks[j] in visited)) { visited[ks[j]] = 1; queue[++tail] = ks[j]; count++ }
    }
    closes = $2; gsub(/[0-9]+/, "#&", closes)
    printf "%s\t%d\t%s\t%s\n", $1, count, closes, $3
  }
' "$tmp/lines.tsv" "$tmp/prs.tsv" | sort -t$'\t' -k2,2nr -k1,1n
