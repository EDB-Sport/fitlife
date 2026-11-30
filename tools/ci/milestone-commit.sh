#!/usr/bin/env bash
# milestone-commit: the commit a milestone acceptance run deploys (issue #694). Tested by milestone-commit.test.sh.
# .github/workflows/milestone-acceptance.yml runs it from the repo root, in a checkout that has every branch and tag.
#
# REF  a branch, tag or commit; empty means develop. A branch name is the branch on origin.
#
# Only a commit that is in develop or main is accepted: its scripts and Bicep run with the production secrets. And
# only one that has the milestone run: an older checkout can lack the script that stops the group (#651).
# Writes sha=<full SHA> to $GITHUB_OUTPUT; writes nothing if it refuses.
set -euo pipefail

ref=${REF:-develop}

resolve() { git rev-parse --verify --quiet --end-of-options "$1^{commit}"; }

if ! sha=$(resolve "origin/$ref") && ! sha=$(resolve "$ref"); then
  echo "::error::there is no commit named '$ref'"
  exit 1
fi
if ! git merge-base --is-ancestor "$sha" origin/develop && ! git merge-base --is-ancestor "$sha" origin/main; then
  echo "::error::$sha ('$ref') is not in develop or main, so it is not deployed"
  exit 1
fi

if ! git cat-file -e "$sha:tools/ci/milestone-collections.sh" 2>/dev/null; then
  echo "::error::$sha ('$ref') is from before the milestone acceptance run (#694), so it is not deployed"
  exit 1
fi

echo "Deploying $sha ('$ref')"
echo "sha=$sha" >>"${GITHUB_OUTPUT:-/dev/null}"
