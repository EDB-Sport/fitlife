#!/usr/bin/env bash
# Tests for tools/ci/milestone-commit.sh (issue #694): which commit a milestone acceptance run may deploy. Each case
# runs the script in a clone of a throwaway repo, as the workflow's checkout is, so it needs no GitHub.
# Usage: tools/ci/milestone-commit.test.sh   (exit code 0 = every case passes)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

here=$(cd "$(dirname "$0")" && pwd)
script="$here/milestone-commit.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
failures=0

origin="$work/origin"
git init -q -b develop "$origin"
commit() { git -C "$origin" -c user.name=t -c user.email=t@example.test commit -q --allow-empty -m "$1" && git -C "$origin" rev-parse HEAD; }
before=$(commit before-the-milestone-run)
mkdir -p "$origin/tools/ci" && touch "$origin/tools/ci/milestone-collections.sh" && git -C "$origin" add tools
first=$(commit first)
git -C "$origin" tag bookingservice/v0.1.0
tip=$(commit second)
git -C "$origin" switch -q -c main "$first"
hotfix=$(commit hotfix)
git -C "$origin" switch -q -c feature/1-unmerged develop
unmerged=$(commit unmerged)
git -C "$origin" switch -q develop
git clone -q "$origin" "$work/clone"
git -C "$work/clone" switch -q --detach origin/main

# run <ref>: sets $status, $out and $sha (what the script handed on)
run() {
  : > "$work/output"
  out=$(cd "$work/clone" && REF="$1" GITHUB_OUTPUT="$work/output" "$script" 2>&1)
  status=$?
  sha=$(sed -n 's/^sha=//p' "$work/output")
}

# check <description> <condition...>
check() {
  local description=$1
  shift
  if "$@"; then
    echo "PASS  $description"
  else
    echo "FAIL  $description"
    test_report_got "$@"
    test_report_tail output "$out"
    failures=$((failures + 1))
  fi
}
accepts() { # accepts <description> <ref> <sha>
  run "$2"
  check "$1" test "$status/$sha" = "0/$3"
}
refuses() { # refuses <description> <ref> <words of the error>
  run "$2"
  check "$1" test "$status/$sha" = "1/"
  check "$1: the error says why" grep -qF -- "$3" <<<"$out"
}

accepts "develop is the newest commit of origin/develop" develop "$tip"
accepts "an empty ref means develop" "" "$tip"
accepts "an older commit of develop" "$first" "$first"
accepts "a short SHA is handed on in full" "${first:0:10}" "$first"
accepts "a tag on develop" bookingservice/v0.1.0 "$first"
accepts "main, with a commit develop doesn't have" main "$hotfix"
refuses "an unmerged branch" feature/1-unmerged "not in develop or main"
refuses "an unmerged commit" "$unmerged" "not in develop or main"
# Its checkout would lack the scripts the deploy runs, the stop of #651 among them: the group would stay up.
refuses "a commit from before the milestone run" "$before" "from before the milestone acceptance run"
refuses "an unknown name" no-such-branch "no commit"
refuses "something that looks like an option" "--all" "no commit"

[ "$failures" -eq 0 ]
