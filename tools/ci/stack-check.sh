#!/usr/bin/env bash
# Fails a pull request that targets develop but is built on another open PR's branch (issue #110).
# Another open PR is a parent when it has a lower number than this PR and shares commits with
# it that aren't on develop (one of their merge bases, `git merge-base --all`, isn't on develop). It doesn't matter whether the
# parent has moved on since: shared commits, not the parent's current tip, are what a reviewer
# sees twice. The lower-number rule keeps the bottom of a stack passing while its child is open.
# If the lower-numbered PR is itself built on this one (numbers reversed), this PR is the bottom
# and passes, also after develop was merged into it: all of its own commits that aren't on develop
# (merge commits aside) are in the other PR. The other PR is the one that is stacked, but it is
# not caught.
# Inputs (environment):
#   BASE_REF     the PR's base branch; only a PR whose base is develop is checked
#   HEAD_SHA     the PR's head commit
#   PR_NUMBER    this PR's number
#   HEAD_BRANCH  the PR's head branch (never its own parent)
#   OPEN_PRS     the open PRs, one "<number> <head branch> [<base branch>]" per line (base defaults to
#                develop); when unset, read with gh
#                (needs GH_TOKEN and GITHUB_REPOSITORY)
#   DEVELOP_REF  default origin/develop
#   BRANCH_PREFIX  default origin/ (where the open PRs' branches are found)
# Commits on the other PR's own base branch aren't that PR's commits (issue #316): a hotfix PR into main
# shares main's release merge with a back-merge into develop, which doesn't make it the back-merge's parent.
# A PR from a fork has no branch here, so it can be checked but never be a parent.
# It also fails a PR whose head contains an open PR's branch merged into it with a merge commit, instead
# of the child being retargeted to develop after this PR merges (issue #915, METHODOLOGY §2.1): that PR's
# tip is in this head and not on develop, and isn't on this head's first-parent chain (a parent this
# branch was built on is), so a merge brought it in.
set -uo pipefail

develop_ref=${DEVELOP_REF:-origin/develop}
prefix=${BRANCH_PREFIX-origin/}

[ "${BASE_REF:-}" = develop ] || { echo "Base is '${BASE_REF:-}', not develop: nothing to check."; exit 0; }

if [ -z "${OPEN_PRS+x}" ]; then
  OPEN_PRS=$(gh pr list -R "$GITHUB_REPOSITORY" --state open --limit 1000 \
    --json number,headRefName,baseRefName,isCrossRepository \
    --jq '.[] | select(.isCrossRepository | not) | "\(.number) \(.headRefName) \(.baseRefName)"') || {
    echo "::error::Could not list the open PRs."
    exit 2
  }
fi

# sibling_source <number> <tip>: succeeds, printing "#<m> (<branch>)", when the candidate is a sibling,
# not a parent (issue #116). A candidate is a parent when all its own unmerged commits are in this PR.
# When some aren't, it is a sibling if every unmerged commit it shares with this PR (each merge base
# not on develop) is also on a lower-numbered open PR's branch that isn't built on the candidate: the
# shared commits come from that PR, so setting the base to the candidate would be the wrong advice.
# Only a lower number can be the source, as for parents: when a parent has moved on, the graph can't
# tell it from its other children, and a PR stacked on this one always holds the shared commits too.
# So a moved parent keeps its base advice, and the chain of sources always ends at a parent.
sibling_source() {
  local candidate=$1 tip=$2 number branch other base covered
  [ -n "$(git rev-list -n 1 "$tip" "^$develop_ref" "^$HEAD_SHA")" ] || return 1
  while read -r number branch _; do
    [ -n "${number:-}" ] && [ -n "${branch:-}" ] || continue
    [ "$number" = "$candidate" ] || [ "$branch" = "${HEAD_BRANCH:-}" ] && continue
    [ "$number" -lt "$candidate" ] || continue # the lower number is the source, as for parents
    other=$(git rev-parse --verify --quiet "${prefix}${branch}^{commit}") || continue
    git merge-base --is-ancestor "$tip" "$other" && continue # built on the candidate
    covered=1
    while read -r base; do
      [ -n "$base" ] || continue
      git merge-base --is-ancestor "$base" "$develop_ref" && continue
      git merge-base --is-ancestor "$base" "$other" || covered=0
    done < <(git merge-base --all "$tip" "$HEAD_SHA")
    [ "$covered" -eq 1 ] && { echo "#$number ($branch)"; return 0; }
  done <<<"${OPEN_PRS:-}"
  return 1
}

failed=0
first_parent_chain=$(git rev-list --first-parent "$HEAD_SHA" 2>/dev/null)
while read -r number branch pr_base; do
  [ -n "${number:-}" ] && [ -n "${branch:-}" ] || continue
  [ "$branch" = "${HEAD_BRANCH:-}" ] && continue
  tip=$(git rev-parse --verify --quiet "${prefix}${branch}^{commit}") || continue
  # The open PR's branch was merged into this one (issue #915, METHODOLOGY §2.1): its tip is in this
  # head and not on develop, and it isn't on this head's first-parent chain, so this branch wasn't
  # built on it. A parent from a stack is on that chain and gets the base advice below.
  if git merge-base --is-ancestor "$tip" "$HEAD_SHA" 2>/dev/null \
    && ! git merge-base --is-ancestor "$tip" "$develop_ref" \
    && ! grep -q -x -F -- "$tip" <<<"$first_parent_chain"; then
    failed=1
    echo "::error::This PR targets develop but contains the commits of #$number ($branch), an open PR: a child is not merged into its parent's branch."
    echo "Retarget #$number to develop after this PR merges, then merge develop into it (docs/METHODOLOGY.md §2.1)."
    continue
  fi
  [ "$number" -lt "${PR_NUMBER:?}" ] || continue # only a lower-numbered PR is a parent
  # This PR is beneath that one (numbers reversed) when its own commits are all in the other tip. Merge
  # commits don't count: develop merged into this PR is a merge commit the other PR can't have (issue #140).
  [ -z "$(git rev-list -n 1 --no-merges "$HEAD_SHA" "^$develop_ref" "^$tip")" ] && continue
  # The other PR's base branch (default develop): commits on it aren't that PR's own commits.
  other_base_ref=$(git rev-parse --verify --quiet "${prefix}${pr_base:-}^{commit}") || other_base_ref=$develop_ref
  shared_unmerged=0
  while read -r base; do
    [ -n "$base" ] || continue
    git merge-base --is-ancestor "$base" "$develop_ref" && continue
    git merge-base --is-ancestor "$base" "$other_base_ref" || shared_unmerged=1
  done < <(git merge-base --all "$tip" "$HEAD_SHA")
  [ "$shared_unmerged" -eq 1 ] || continue # only develop in common (or nothing)
  failed=1
  if sibling_of=$(sibling_source "$number" "$tip"); then
    echo "::error::This PR targets develop and shares unmerged commits with #$number ($branch), but #$number is not its parent: those commits also belong to ${sibling_of}."
    echo "Don't retarget this PR to $branch: follow the advice for the PR those commits come from."
    continue
  fi
  echo "::error::This PR targets develop but contains the commits of #$number ($branch), which aren't on develop."
  echo "Either merge #$number first, or set the base to $branch (retarget to develop after #$number merges). After you change the base, re-run this check: a base change does not start it."
done <<<"${OPEN_PRS:-}"

[ "$failed" -eq 0 ] && echo "No open PR's commits found beneath this PR."
exit "$failed"
