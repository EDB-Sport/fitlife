#!/usr/bin/env bash
# Opens the back-merge PR main → develop after a release or hotfix on main (issue #341, METHODOLOGY section 2.1),
# so no release is forgotten on its way back into develop. A person still reviews and merges it (section 3).
# The head is main itself, so nothing is pushed. If a back-merge PR is already open, it is updated, not doubled.
# The release ref and PR come from GitHub's merge commit: "Merge pull request #12 from <owner>/release/1.2.0".
# On a merge conflict the PR still opens; the body says how a person resolves it on a branch.
# Usage: TAGS="<release tags>" GITHUB_REPOSITORY=<owner/repo> tools/ci/back-merge-pr.sh [--print]
#   (from the repo root, with origin/develop fetched; gh needs GH_TOKEN; --print prints the title and body, no gh)
# Tests: tools/ci/back-merge-pr.test.sh
set -uo pipefail

develop=${DEVELOP_REF:-origin/develop}
repo=${GITHUB_REPOSITORY:-}
tags=${TAGS:-}

subject=$(git log -1 --format=%s HEAD)
release_ref=$(grep -oE '(release|hotfix)/[^ ]+' <<<"$subject" | head -1)
release_ref=${release_ref:-main}
release_pr=$(sed -nE 's/^Merge pull request #([0-9]+) .*/\1/p' <<<"$subject")

title="Back-merge $release_ref into develop"

if [ -n "$tags" ]; then
  tag_list=$(sed -E 's/^ +| +$//g; s/ +/`, `/g; s/.*/`&`/' <<<"$tags")
  tag_line="Release tags: $tag_list."
else
  tag_line="No new version was tagged by this merge."
fi

if [ -n "$release_pr" ]; then
  link="Refs #$release_pr"
  from="$release_ref (#$release_pr)"
else
  link="Refs: no release PR found in the merge commit \"$subject\""
  from=$release_ref
fi

body="$link

## What changed and why
Merges main back into develop after $from, so develop has every release and hotfix change (METHODOLOGY section 2.1). Opened by the release workflow (#341); a person reviews and merges it with a merge commit.

$tag_line

On a merge conflict: main is protected, so resolve it on a branch. Create \`backmerge/<version>\` from main, merge develop into it, resolve, open that branch's PR into develop, and close this one.

## Tests
- [ ] The change started with a failing test (or executable acceptance check)
- [ ] No existing test was changed or removed
The changes were reviewed and tested in their own PRs into develop and in the release PR; this PR adds no change of its own."

if [ "${1-}" = --print ]; then
  printf '%s\n%s\n' "$title" "$body"
  exit 0
fi

if git merge-base --is-ancestor HEAD "$develop"; then
  echo "develop already has main ($(git rev-parse --short HEAD)): no back-merge PR needed."
  exit 0
fi

body_file=$(mktemp)
trap 'rm -f "$body_file"' EXIT
printf '%s\n' "$body" >"$body_file"

open_pr=$(gh pr list --repo "$repo" --base develop --head main --state open --json number --jq '.[0].number // empty') || exit 1
if [ -n "$open_pr" ]; then
  echo "Updating the open back-merge PR #$open_pr: $title"
  gh pr edit "$open_pr" --repo "$repo" --title "$title" --body-file "$body_file"
else
  echo "Opening the back-merge PR: $title"
  gh pr create --repo "$repo" --base develop --head main --title "$title" --body-file "$body_file"
fi
