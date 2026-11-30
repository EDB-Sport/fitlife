#!/usr/bin/env bash
# Makes a red develop visible (#787). .github/workflows/develop-red.yml runs it when one of the push workflows of a
# commit on develop finishes.
#   - A required check of develop failed on the commit: opens the issue "develop is red" (label develop-red), with the
#     failing checks, the first one's first error and the commit. While one is open, no second one is opened.
#   - Every push workflow of the commit succeeded: closes that issue, unless the commit is older than the red one.
#   - Anything else (still running, cancelled): nothing.
# tools/dev/review-ready.sh prints an info line while the issue is open.
# Usage: REPO=<owner/name> SHA=<commit> tools/ci/develop-red.sh   (GH names another gh; PUSH_WORKFLOWS replaces the
#        names of the workflows that run on a push to develop and hold required checks). Tests: develop-red.test.sh
#   exit 0  done; 2  gh failed or a variable is missing
set -uo pipefail

gh_cmd=${GH:-gh}
repo=${REPO:-}
sha=${SHA:-}
push_workflows=${PUSH_WORKFLOWS:-CI api-tests deploy-check security}
label=develop-red
if [ -z "$repo" ] || [ -z "$sha" ]; then
  echo "usage: REPO=<owner/name> SHA=<commit> tools/ci/develop-red.sh" >&2
  exit 2
fi

fail() {
  echo "::error::develop-red: $1" >&2
  exit 2
}

required=$("$gh_cmd" api "repos/$repo/rules/branches/develop" \
  --jq '[.[] | select(.type=="required_status_checks") | .parameters.required_status_checks[].context] | unique | .[]') \
  || fail "could not read the develop ruleset"
[ -n "$required" ] || fail "the develop ruleset lists no required checks"

# filter=latest: a re-run replaces the earlier run. One line per check run: id, name, conclusion, link.
check_runs=$("$gh_cmd" api "repos/$repo/commits/$sha/check-runs?filter=latest&per_page=100" \
  --jq '.check_runs[] | [.id, .name, (.conclusion // "-"), .html_url] | @tsv') || fail "could not read the checks of $sha"

failing="" first_id=""
while IFS=$'\t' read -r id name conclusion url; do
  grep -qxF -- "$name" <<<"$required" || continue
  case "$conclusion" in
    failure | timed_out | startup_failure)
      failing+="- $name: $url"$'\n'
      first_id=${first_id:-$id}
      ;;
  esac
done <<<"$check_runs"

open=$("$gh_cmd" issue list -R "$repo" --label "$label" --state open --json number,body) || fail "could not list the issues"
number=$(jq -r '.[0].number // empty' <<<"$open")

if [ -n "$failing" ]; then
  if [ -n "$number" ]; then
    echo "develop is red, and #$number is already open."
    exit 0
  fi
  error=$("$gh_cmd" api "repos/$repo/check-runs/$first_id/annotations" \
    --jq '[.[] | select(.annotation_level == "failure") | .message][0] // empty') || error=""
  body="A required check failed on a push to \`develop\`.

Red commit: $sha

Failing:
$failing
First error:

\`\`\`
${error:-none given: see the run}
\`\`\`

Whoever merged that commit fixes it or reverts it first (METHODOLOGY section 2.1). Other work and reviews go on.
The next green push to \`develop\` closes this issue."
  # The label exists after the first time; creating it again fails, which is fine.
  "$gh_cmd" label create "$label" -R "$repo" --color B60205 --description "A push to develop failed a required check" \
    >/dev/null 2>&1 || true
  "$gh_cmd" issue create -R "$repo" --title "develop is red" --label "$label" --body "$body" \
    || fail "could not open the issue"
  exit 0
fi

[ -n "$number" ] || exit 0

# Green only when every push workflow has a run of this commit and all of them succeeded.
runs=$("$gh_cmd" api "repos/$repo/actions/runs?head_sha=$sha&event=push&per_page=100" \
  --jq '.workflow_runs[] | [.name, (.conclusion // "-")] | @tsv') || fail "could not read the runs of $sha"
for workflow in $push_workflows; do
  conclusions=$(awk -F '\t' -v name="$workflow" '$1 == name { print $2 }' <<<"$runs")
  if [ -z "$conclusions" ] || grep -qvxF success <<<"$conclusions"; then
    echo "#$number stays open: $workflow hasn't succeeded on $sha."
    exit 0
  fi
done

red=$(jq -r '.[0].body' <<<"$open" | sed -n -E 's/^Red commit: ([0-9a-f]+).*/\1/p' | head -1)
if [ -n "$red" ]; then
  order=$("$gh_cmd" api "repos/$repo/compare/$red...$sha" --jq .status) || fail "could not compare $red with $sha"
  case "$order" in
    ahead | identical) ;;
    *)
      echo "#$number stays open: $sha is not newer than the red commit $red."
      exit 0
      ;;
  esac
fi
"$gh_cmd" issue close "$number" -R "$repo" --comment "Green again: every push workflow succeeded on $sha." \
  || fail "could not close #$number"
