#!/usr/bin/env bash
# One quick check of whether a PR is ready for review (issue #462). Not ready means no review:
# reviewers spend a full review turn on what this sees in seconds.
# Usage: tools/dev/review-ready.sh <pr>
#   exit 0  ready; the info lines (behind develop, develop is red) are not reasons
#   exit 1  not ready: one "not ready: <reason>" line per reason
#   exit 2  could not check (gh failed)
# GH names the GitHub CLI (default gh; on WSL set GH=gh.exe).
# Reasons: a required check (the base's ruleset: main, else develop) whose newest run on the head
# isn't SUCCESS or SKIPPED; a conflict with the base; a base branch that is neither develop
# nor main and has no open PR (a broken stack); a workflow that produces a required check (one of its
# job ids or names is a required check of the base) and changed on develop after the commit that its
# newest required run merged the head into (CI on the head is stale). A draft PR is not a reason: a
# draft can be reviewed (#470).
# That commit is read from the job log: "HEAD is now at <sha> Merge <head> into <commit>" (#789).
# Neither the merge base nor the run's date says it: since GitHub's changelog of 2026-02-19 the test
# merge a run checks out is only rebuilt on a push to the PR branch, a new merge base or when it is
# older than 12 hours, so a new run can test an old develop (in this repo, 11 of 13 reopens checked
# on 2026-11-25 did).
set -uo pipefail

repo=EDB-Sport/fitlife
gh_cmd=${GH:-gh}
pr=${1:?usage: tools/dev/review-ready.sh <pr>}

# jq on Windows prints CRLF (#527): strip the CR from everything read from it.
jq() { command jq "$@" | tr -d '\r'; }

pr_json=$("$gh_cmd" pr view "$pr" -R "$repo" \
  --json mergeable,mergeStateStatus,baseRefName,headRefOid,statusCheckRollup,body) || {
  echo "error: could not read PR #$pr" >&2
  exit 2
}
base=$(jq -r .baseRefName <<<"$pr_json")
head=$(jq -r .headRefOid <<<"$pr_json")

ruleset=develop
[ "$base" = main ] && ruleset=main
required=$("$gh_cmd" api "repos/$repo/rules/branches/$ruleset" \
  --jq '[.[] | select(.type=="required_status_checks") | .parameters.required_status_checks[].context] | unique | .[]') || {
  echo "error: could not read the $ruleset ruleset" >&2
  exit 2
}
if [ -z "$required" ]; then
  echo "error: the $ruleset ruleset lists no required checks" >&2
  exit 2
fi

reasons=()
info=()
newest="" # one line per required check with a run: name, state and link, tab separated

# The newest run of a check name wins (a re-run replaces the earlier run). The rollup isn't in time
# order, so pick by startedAt; a run that hasn't started yet (no startedAt, or gh's 0001-01-01) is
# the newest. A status context has .context and .state; a check run has .name and .status/.conclusion.
while IFS= read -r check; do
  entry=$(jq -r --arg n "$check" '
    [(.statusCheckRollup // [])[]
      | {name: (.name // .context),
         state: (if .__typename == "StatusContext" then .state
                 elif .status == "COMPLETED" then .conclusion
                 else .status end),
         link: (.detailsUrl // .targetUrl // ""),
         started: (if (.startedAt // "") == "" or (.startedAt | startswith("0001-")) then "9999"
                   else .startedAt end)}]
    | map(select(.name == $n)) | sort_by(.started) | last // empty
    | "\(.state)\t\(.link)"' <<<"$pr_json")
  if [ -z "$entry" ]; then
    reasons+=("required check $check has no run on the head")
    continue
  fi
  state=${entry%%$'\t'*}
  link=${entry#*$'\t'}
  newest+="$check"$'\t'"$entry"$'\n'
  case "$state" in
    SUCCESS|SKIPPED) ;;
    *) reasons+=("required check $check is $state on the head${link:+: $link}") ;;
  esac
done <<<"$required"

[ "$(jq -r .mergeable <<<"$pr_json")" = CONFLICTING ] && reasons+=("conflicts with $base: merge or rebase it")

if [ "$base" != develop ] && [ "$base" != main ]; then
  open_heads=$("$gh_cmd" pr list -R "$repo" --state open --limit 1000 \
    --json headRefName --jq '.[].headRefName') || {
    echo "error: could not list the open PRs" >&2
    exit 2
  }
  grep -qxF -- "$base" <<<"$open_heads" \
    || reasons+=("base $base has no open PR: a broken stack; retarget the PR to develop or reopen its parent")
fi

# Behind develop is information only, unless CI ran without a workflow change that develop has. The
# compare is head...develop, so its files are the develop side since the merge base (a change before
# it is in the head, so every run had it) and ahead_by counts the develop commits this PR doesn't have.
behind_json=$("$gh_cmd" api "repos/$repo/compare/$head...develop") || {
  echo "error: could not compare the head with develop" >&2
  exit 2
}
# Job ids and job names of a workflow (YAML on stdin): the names GitHub gives its checks. A job's
# name: is its check's name when it has one; the id is matched too, which can only over-match.
job_check_names() {
  awk '
    /^jobs:/ { injobs = 1; next }
    /^[^ #]/ { injobs = 0 }
    injobs && /^  [A-Za-z0-9_-]+:[ \t]*$/ { id = $0; sub(/^  /, "", id); sub(/:.*/, "", id); print id }
    injobs && /^    name:/ { n = $0; sub(/^    name:[ \t]*/, "", n); gsub(/"/, "", n); print n }
  '
}

# The required checks a workflow produces: its job names that are required checks of the base.
required_of() {
  local name
  while IFS= read -r name; do
    grep -qxF -- "$name" <<<"$required" && echo "$name"
  done < <(job_check_names <<<"$1")
}

# A job's log holds escape sequences: a newer gh only prints it with the flag, an older gh doesn't know the flag.
job_log() {
  local url="repos/$repo/actions/jobs/$1/logs"
  "$gh_cmd" api "$url" --allow-escape-sequences 2>/dev/null || "$gh_cmd" api "$url"
}

# judge <workflow> <its required checks>: adds the workflow to stale when the newest run of one of
# the checks merged the head into a commit without develop's latest change to the workflow, and to
# unknown when no job log of that run says which commit it was.
judge() {
  local wf=$1 name line state link run runs="" not_green="" jobs job log merged unreadable since
  while IFS= read -r name; do
    line=$(awk -F '\t' -v n="$name" '$1 == n' <<<"$newest")
    [ -n "$line" ] || continue # no run on the head: already a reason
    IFS=$'\t' read -r name state link <<<"$line"
    run=""
    [[ $link =~ /actions/runs/([0-9]+)/job/ ]] && run=${BASH_REMATCH[1]}
    runs+="${run:--}"$'\n'
    case "$state" in SUCCESS|SKIPPED) ;; *) not_green+="${run:--} " ;; esac
  done <<<"$2"

  for run in $(sort -u <<<"$runs"); do
    # Every job of a run checks out the same merge, so any finished job can say it (a skipped one has no log).
    jobs=$(jq -r --arg run "$run" '(.statusCheckRollup // [])[]
      | select(.status == "COMPLETED" and .conclusion != "SKIPPED")
      | (.detailsUrl // "") | capture("/actions/runs/" + $run + "/job/(?<job>[0-9]+)") | .job' <<<"$pr_json")
    merged="" unreadable=""
    for job in $jobs; do
      if ! log=$(job_log "$job"); then
        unreadable=1
        continue
      fi
      if line=$(grep -a -m1 -oE "HEAD is now at [0-9a-f]+ Merge $head into [0-9a-f]+" <<<"$log"); then
        merged=${line##* }
        break
      fi
    done
    if [ -z "$merged" ]; then
      if [ -n "$unreadable" ]; then
        echo "error: could not read a job log of run $run" >&2
        exit 2
      fi
      [[ " $not_green" == *" $run "* ]] && continue # already a reason
      unknown+=("$wf")
      return
    fi
    since=$("$gh_cmd" api "repos/$repo/compare/$merged...develop") || {
      echo "error: could not compare $merged with develop" >&2
      exit 2
    }
    if jq -r '(.files // [])[] | .filename' <<<"$since" | grep -qxF -- "$wf"; then
      stale+=("$wf")
      return
    fi
  done
}

behind=$(jq -r .ahead_by <<<"$behind_json")
if [ "$behind" -gt 0 ]; then
  info+=("info: $behind commit(s) behind develop (not a reason: the ruleset isn't strict)")
  changed=$(jq -r '[(.files // [])[] | .filename | select(startswith(".github/workflows/"))] | .[]' <<<"$behind_json")
  stale=()
  unknown=()
  while IFS= read -r wf; do
    [ -n "$wf" ] || continue
    yaml=$("$gh_cmd" api "repos/$repo/contents/$wf?ref=develop" -H 'Accept: application/vnd.github.raw') || {
      echo "error: could not read $wf on develop" >&2
      exit 2
    }
    checks=$(required_of "$yaml")
    [ -z "$checks" ] || judge "$wf" "$checks"
  done <<<"$changed"
  if [ ${#stale[@]} -gt 0 ]; then
    workflows=$(IFS=', '; echo "${stale[*]}")
    reasons+=("CI on the head is stale: develop changed $workflows since the develop that CI ran on; update the branch from develop")
  fi
  if [ ${#unknown[@]} -gt 0 ]; then
    workflows=$(IFS=', '; echo "${unknown[*]}")
    reasons+=("CI on the head is stale: develop changed $workflows since the merge base, and no job log says which develop CI ran on; update the branch from develop")
  fi
fi

# While develop is red (#787, tools/ci/develop-red.sh) its issue is open. Information only; a failed read says nothing.
red=$("$gh_cmd" issue list -R "$repo" --label develop-red --state open --json number --jq '.[0].number // empty' 2>/dev/null |
  tr -d '\r') || red=""
[ -z "$red" ] || info+=("info: develop is red (#$red): merging develop in now brings the break into this PR")

for line in ${info[@]+"${info[@]}"}; do echo "$line"; done
if [ ${#reasons[@]} -eq 0 ]; then
  echo "PR #$pr is ready for review."
  exit 0
fi
for reason in "${reasons[@]}"; do echo "not ready: $reason"; done
exit 1
