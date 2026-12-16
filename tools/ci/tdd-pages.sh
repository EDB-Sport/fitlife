#!/usr/bin/env bash
# Builds the TDD page of the GitHub Pages site (#1378): for each issue, its first red: commit (the failing test) and its
# first green: commit (the code that makes it pass), read from the git history of the checkout, so the order is shown
# for every issue, not only told. tools/ci/reports-pages.sh calls it; .github/workflows/reports-pages.yml deploys it at
# https://edb-sport.github.io/fitlife/tdd/
# - A commit counts when its subject starts with red: or green: (merge commits don't); its issue is the last (#n) in
#   the subject. First means the oldest commit time.
# - The red: came first when the first red: commit is in the history of the first green: commit (git merge-base
#   --is-ancestor): the green: was written on top of the red:.
# - The services of an issue are the src/<Service>/ folders its first green: commit changes. Above the table, per
#   service, the issues whose first green: changes it, and of those how many had the red: first.
# Writes $SITE/tdd/index.html: one <main>, tools/ci/pages.css, tables with a caption and scoped headers (#1360, #1363).
# Usage: REPO=<owner/name> tools/ci/tdd-pages.sh   (SITE names the site folder, default site; CHECKOUT the git checkout,
#        default the one this script is in; NOW fixes the time, e.g. 2026-12-10T12:00:00Z). Tests: tdd-pages.test.sh
#   exit 0  page written; 1  the checkout is shallow or git failed (nothing is written); 2  REPO is missing or no jq
set -euo pipefail

repo=${REPO:-}
if [ -z "$repo" ]; then
  echo "usage: REPO=<owner/name> tools/ci/tdd-pages.sh" >&2
  exit 2
fi
command -v jq >/dev/null || { echo "tdd-pages.sh needs jq" >&2; exit 2; }
here=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
checkout=${CHECKOUT:-$here}
site=${SITE:-site}
now=$(jq -nr --arg now "${NOW:-}" 'if $now == "" then now | floor else $now | fromdateiso8601 end')

if [ "$(git -C "$checkout" rev-parse --is-shallow-repository)" != false ]; then
  echo "tdd-pages: the checkout $checkout is shallow, so the red: and green: commits are missing (fetch-depth: 0)" >&2
  exit 1
fi
head=$(git -C "$checkout" rev-parse HEAD)

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

# One line per red: or green: commit with an issue, oldest first: kind, issue, commit time, sha, services (", ").
# Then the first of each kind per issue.
git -C "$checkout" log --reverse --no-merges -E --grep='^(red|green):' --format='@@%x09%H%x09%ct%x09%s' --name-only >"$work/log"
awk -F '\t' '
  function flush(   i, j, t, out) {
    if (sha == "") return
    for (i = 2; i <= k; i++) for (j = i; j > 1 && list[j - 1] > list[j]; j--) { t = list[j]; list[j] = list[j - 1]; list[j - 1] = t }
    out = ""
    for (i = 1; i <= k; i++) out = out (i > 1 ? ", " : "") list[i]
    print kind "\t" issue "\t" ct "\t" sha "\t" out
    sha = ""
  }
  /^@@\t/ {
    flush()
    subject = $0; sub(/^@@\t[^\t]*\t[^\t]*\t/, "", subject)
    kind = ""
    if (subject ~ /^red:/) kind = "red"; else if (subject ~ /^green:/) kind = "green"
    issue = ""; rest = subject
    while (match(rest, /\(#[0-9]+\)/)) { issue = substr(rest, RSTART + 2, RLENGTH - 3); rest = substr(rest, RSTART + RLENGTH) }
    if (kind == "" || issue == "") next
    sha = $2; ct = $3; k = 0; split("", seen)
    next
  }
  sha != "" && /^src\/[^\/]+\// {
    name = substr($0, 5); name = substr(name, 1, index(name, "/") - 1)
    if (!(name in seen)) { seen[name] = 1; list[++k] = name }
  }
  END { flush() }' "$work/log" | sort -t "$(printf '\t')" -s -k3,3n | awk -F '\t' '!first[$1 FS $2]++' >"$work/firsts"

# For each issue with both: was its first red: in the history of its first green:?
: >"$work/order"
awk -F '\t' '{ sha[$2 FS $1] = $4; issues[$2] = 1 }
  END { for (i in issues) if ((i FS "red") in sha && (i FS "green") in sha) print i, sha[i FS "red"], sha[i FS "green"] }' \
  "$work/firsts" | while read -r issue red green; do
  if git -C "$checkout" merge-base --is-ancestor "$red" "$green"; then echo "$issue yes"; else echo "$issue no"; fi
done >"$work/order"

jq -nr --rawfile css "$here/pages.css" --rawfile firsts "$work/firsts" --rawfile order "$work/order" \
  --arg repo "$repo" --arg head "$head" --argjson now "$now" '
  def esc: tostring | gsub("&"; "&amp;") | gsub("<"; "&lt;") | gsub(">"; "&gt;") | gsub("\""; "&quot;");
  def when: tonumber | strftime("%Y-%m-%d %H:%M");
  "https://github.com/\($repo)" as $url
  | ([ $order | split("\n")[] | select(length > 0) | split(" ") | { key: .[0], value: .[1] } ] | from_entries) as $first
  | [ $firsts | split("\n")[] | select(length > 0) | split("\t")
      | { kind: .[0], issue: (.[1] | tonumber), ct: .[2], sha: .[3], services: (.[4] | if . == "" then [] else split(", ") end) } ]
  | group_by(.issue)
  | map((map(select(.kind == "red"))[0]) as $red | (map(select(.kind == "green"))[0]) as $green
      | { issue: .[0].issue, red: $red, green: $green,
          red_first: (if $red == null then "no" elif $green == null then "not yet" else $first["\(.[0].issue)"] end) })
  | sort_by(-.issue) as $issues
  | [ $issues[] | select(.green != null) | .red_first as $rf | .green.services[] | { service: ., red_first: $rf } ]
  | group_by(.service) | map({ service: .[0].service, issues: length, red_first: map(select(.red_first == "yes")) | length })
  | . as $services
  | def commit($c; $none): if $c == null then $none
      else "<a href=\"\($url)/commit/\($c.sha)\">\($c.sha[0:7])</a> \($c.ct | when)" end;
  "<!DOCTYPE html>
<html lang=\"en\">
<head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">
<title>FitLife TDD: red before green</title>
<style>
\($css)</style></head>
<body>
<main>
<h1>FitLife TDD: red before green</h1>
<p>For each issue, its first <code>red:</code> commit (a failing test) and its first <code>green:</code> commit (the code that makes it pass), read from the git history of develop commit <a href=\"\($url)/commit/\($head)\">\($head[0:7])</a> on \($now | strftime("%Y-%m-%d %H:%M")) UTC. The <code>red:</code> came first when it is in the history of the <code>green:</code>. Times are UTC. <a href=\"../index.html\">Back to the reports</a>.</p>
<p>\($issues | length) issues; \([ $issues[] | select(.red_first == "yes") ] | length) with the <code>red:</code> first.</p>
<section><h2>Per service</h2>
<table><caption>Issues per service: the services the first green: commit changes (src/&lt;Service&gt;/)</caption>
<tr><th scope=\"col\">Service</th><th scope=\"col\">Issues</th><th scope=\"col\">Of those, red: first</th></tr>
\([ $services[] | "<tr><th scope=\"row\">\(.service | esc)</th><td>\(.issues)</td><td>\(.red_first)</td></tr>" ] | join("\n"))
</table></section>
<section><h2>Per issue</h2>
<table><caption>The first red: and green: commit of each issue, newest issue first</caption>
<tr><th scope=\"col\">Issue</th><th scope=\"col\">First red: commit</th><th scope=\"col\">First green: commit</th><th scope=\"col\">Red: first</th><th scope=\"col\">Services</th></tr>
\([ $issues[] | "<tr><th scope=\"row\"><a href=\"\($url)/issues/\(.issue)\">#\(.issue)</a></th><td>\(commit(.red; "no red: commit"))</td><td>\(commit(.green; "no green: commit"))</td><td>\(.red_first)</td><td>\(.green.services // [] | join(", ") | esc)</td></tr>" ] | join("\n"))
</table></section>
</main>
</body>
</html>"' >"$work/index.html"

rm -rf "$site/tdd"
mkdir -p "$site/tdd"
cp "$work/index.html" "$site/tdd/"
echo "tdd-pages: $site/tdd/ written"
