#!/usr/bin/env bash
# Tests for tools/ci/pr-label.sh (#652): every prefix in its table maps to its label, an unknown prefix adds
# nothing and does not fail, and a title edit replaces the old category label.
# Usage: tools/ci/pr-label.test.sh   (exit 0 = every case passes)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

here=$(cd "$(dirname "$0")" && pwd)
script="$here/pr-label.sh"
failures=0
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

# expect_label <case name> <expected output> <title> [old title]
# The script runs with --dry-run: it prints one "add <label>"/"remove <label>" line per change and touches nothing.
expect_label() {
  local name=$1 want=$2 title=$3 old=${4-}
  local out status
  out=$(PR_TITLE="$title" OLD_TITLE="$old" "$script" --dry-run 2>&1)
  status=$?
  if [ "$status" -eq 0 ] && [ "$out" = "$want" ]; then
    pass "$name"
  else
    fail "$name (exit $status, want '$want')"
    echo "      title: '$title'  old title: '$old'"
    echo "      got:   '$out'"
  fi
}

# One line per prefix in the table. The test keeps its own copy of the mapping on purpose: a table line
# removed or changed in the script must fail here, not pass silently (#652).
while IFS='|' read -r prefix label; do
  [ -n "$prefix" ] || continue
  expect_label "$prefix: sets $label" "add $label" "$prefix: a title"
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
Azure|setup
Docker|docker
Dockerfiles|docker
Fix|bug
Release|release
Hotfix|release
CASES

# A table prefix also matches when the title continues after it with a space or "/". These are the real titles
# from the last 300 PRs that need it (review of #690); the Release/Hotfix ones are why the owner created the
# release label (O13).
expect_label "Release v0.1.0, no colon" "add release" "Release v0.1.0"
expect_label "Release with a version" "add release" "Release v0.1.0: runtime image without the Trivy findings"
expect_label "Hotfix with a service and version" "add release" \
  "Hotfix BookingService 0.1.1: a runtime image without HIGH or CRITICAL findings"
expect_label "Release gate" "add release" "Release gate: count libs/ files a service links in (#182)"
expect_label "Back-merge release" "add release" "Back-merge release v0.1.0 into develop"
expect_label "Docker Hub namespace" "add docker" "Docker Hub namespace: albertarnason instead of edbsport (#184)"
expect_label "Fix red develop" "add bug" "Fix red develop: dotnet format on code merged before the style rules (#122)"
expect_label "Fix the red develop build" "add bug" \
  "Fix the red develop build: code merged next to #59 in its style rules (#12)"
expect_label "a doc name after the prefix" "add documentation" \
  "METHODOLOGY §2.1: start branches the way the §2.2 block does (#518)"
expect_label "CI stack-check" "add github_actions" "CI stack-check: fail a PR built on another open PR's branch (#110)"
expect_label "a tools/dev path" "add github_actions" "tools/dev/check.sh: run the local checks (#603)"
expect_label "Azure thin slice" "add setup" "Azure thin slice: Bicep + ACI (Caddy → Nginx → service → UI) and deploy.yml"
expect_label "a service name and more text" "add feature" "IdentityService skeleton in the compose stack (#232)"
# A dot is not a word boundary: a workflow file stays CI work, and not a release or a bare CI prefix
expect_label "release.yml stays a CI label" "add github_actions" \
  "release.yml: tags, Docker Hub push and Trivy on merge to main (#95)"
expect_label "ci.yml stays a CI label" "add github_actions" "ci.yml: the build (#5)"
# Not prefixes the repo uses today (review of #690): no title in the last 300 starts with them
expect_label "Setup: adds nothing" "" "Setup: a title"
expect_label "Bug: adds nothing" "" "Bug: a title"
# tests-modified and contract-change are set from the diff by tools/ci/diff-scan.sh, never from the title
# (review of #690): a title edit must not remove a label the diff set correctly. These prefixes add no label.
expect_label "Tests: adds nothing" "" "Tests: a title"
expect_label "Contracts: adds nothing" "" "Contracts: a title"
expect_label "Postman mock" "" "Postman mock: a local mock server in compose (#279)"

expect_label "a lowercase prefix maps too" "add documentation" "docs: a title"
expect_label "a prefix is trimmed" "add feature" "  Booking  : a title"
expect_label "an unknown prefix adds nothing" "" "Something else: a title"
expect_label "a title without a colon adds nothing" "" "A title with no prefix"
expect_label "an empty prefix adds nothing" "" ": a title"
expect_label "a title edit replaces the old category label" "$(printf 'remove feature\nadd documentation')" \
  "Docs: a title" "Booking: a title"
expect_label "an edit inside one category adds the label again, with no removal" "add documentation" \
  "docs: a title" "Docs: another title"
expect_label "an edit to an unknown prefix removes the old label" "remove feature" \
  "Something else: a title" "Booking: a title"
expect_label "an edit from an unknown prefix adds the label" "add documentation" \
  "Docs: a title" "Something else: a title"

# The apply path: a gh stub first on PATH records the arguments the script would send.
mkdir -p "$work/bin"
cat > "$work/bin/gh" <<'STUB'
#!/usr/bin/env bash
printf '%s\n' "$*" >> "$GH_ARGS"
STUB
chmod +x "$work/bin/gh"

# expect_apply <case name> <gh arguments after "pr edit 7 -R edb/fitlife"> <title> [old title]
expect_apply() {
  local name=$1 want=$2 title=$3 old=${4-}
  local out status got
  : > "$work/args"
  out=$(PATH="$work/bin:$PATH" GH_ARGS="$work/args" PR_TITLE="$title" OLD_TITLE="$old" \
    PR_NUMBER=7 REPO=edb/fitlife GH_TOKEN=token "$script" 2>&1)
  status=$?
  got=$(cat "$work/args")
  if [ "$status" -eq 0 ] && [ "$out" = "pr-label: edb/fitlife#7 $want" ] \
    && [ "$got" = "pr edit 7 -R edb/fitlife $want" ]; then
    echo "PASS  $name"
  else
    echo "FAIL  $name (exit $status)"
    echo "      want gh: pr edit 7 -R edb/fitlife $want"
    echo "      got gh:  $got"
    echo "      output:  $out"
    failures=$((failures + 1))
  fi
}

expect_apply "applying adds the label" "--add-label feature" "Booking: a title"
expect_apply "applying replaces the old label on an edit" \
  "--remove-label feature --add-label documentation" "Docs: a title" "Booking: a title"

# Without PR_NUMBER, REPO or GH_TOKEN the script refuses to apply, and nothing reaches gh
out=$(PATH="$work/bin:$PATH" PR_TITLE="Booking: a title" "$script" 2>&1)
status=$?
if [ "$status" -eq 2 ]; then
  echo "PASS  applying without the gh environment exits 2"
else
  echo "FAIL  applying without the gh environment exits 2 (exit $status: $out)"
  failures=$((failures + 1))
fi

# A title with no matching prefix applies nothing and does not fail
: > "$work/args"
out=$(PATH="$work/bin:$PATH" GH_ARGS="$work/args" PR_TITLE="Something else: a title" \
  PR_NUMBER=7 REPO=edb/fitlife GH_TOKEN=token "$script" 2>&1)
status=$?
if [ "$status" -eq 0 ] && [ ! -s "$work/args" ]; then
  echo "PASS  applying with no matching prefix calls gh not at all"
else
  echo "FAIL  applying with no matching prefix calls gh not at all (exit $status: $out)"
  failures=$((failures + 1))
fi

if [ "$failures" -ne 0 ]; then
  echo "$failures case(s) failed"
  exit 1
fi
exit 0
