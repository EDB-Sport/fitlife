#!/usr/bin/env bash
# Tests for tools/ci/pr-label.sh (#652): every prefix in its table maps to its label, an unknown prefix adds
# nothing and does not fail, and a title edit replaces the old category label.
# Usage: tools/ci/pr-label.test.sh   (exit 0 = every case passes)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

here=$(cd "$(dirname "$0")" && pwd)
script="$here/pr-label.sh"
failures=0

# expect <case name> <expected output> <title> [old title]
# The script runs with --dry-run: it prints one "add <label>"/"remove <label>" line per change and touches nothing.
expect() {
  local name=$1 want=$2 title=$3 old=${4-}
  local out status
  out=$(PR_TITLE="$title" OLD_TITLE="$old" "$script" --dry-run 2>&1)
  status=$?
  if [ "$status" -eq 0 ] && [ "$out" = "$want" ]; then
    echo "PASS  $name"
  else
    echo "FAIL  $name (exit $status, want '$want')"
    echo "      title: '$title'  old title: '$old'"
    echo "      got:   '$out'"
    failures=$((failures + 1))
  fi
}

# One line per prefix in the table. The test keeps its own copy of the mapping on purpose: a table line
# removed or changed in the script must fail here, not pass silently (#652).
while IFS='|' read -r prefix label; do
  [ -n "$prefix" ] || continue
  expect "$prefix: sets $label" "add $label" "$prefix: a title"
done <<'CASES'
Booking|feature
Membership|feature
Member portal|feature
Messaging|feature
Identity|feature
IdentityService|feature
Notification|feature
MCP server|feature
Authentication|feature
Gateway|feature
Docs|documentation
README|documentation
AGENTS.md|documentation
GLOSSARY|documentation
METHODOLOGY|documentation
PR template|documentation
Contracts|contract-change
Postman|contract-change
Tests|tests-modified
CI|github_actions
Build|github_actions
stack-check|github_actions
tdd-check|github_actions
deploy-check|github_actions
tools/ci|github_actions
tools/dev|github_actions
build(deps)|dependencies
Dependabot|dependencies
Refactor|refactor
Setup|setup
Azure|setup
Docker|docker
Dockerfiles|docker
Bug|bug
Fix|bug
Release|release
Hotfix|release
CASES

expect "a lowercase prefix maps too" "add documentation" "docs: a title"
expect "a prefix is trimmed" "add feature" "  Booking  : a title"
expect "an unknown prefix adds nothing" "" "Something else: a title"
expect "a title without a colon adds nothing" "" "A title with no prefix"
expect "an empty prefix adds nothing" "" ": a title"
expect "a title edit replaces the old category label" "$(printf 'remove feature\nadd documentation')" \
  "Docs: a title" "Booking: a title"
expect "an edit inside one category adds the label again, with no removal" "add documentation" \
  "docs: a title" "Docs: another title"
expect "an edit to an unknown prefix removes the old label" "remove feature" \
  "Something else: a title" "Booking: a title"
expect "an edit from an unknown prefix adds the label" "add documentation" \
  "Docs: a title" "Something else: a title"

if [ "$failures" -ne 0 ]; then
  echo "$failures case(s) failed"
  exit 1
fi
exit 0
