#!/usr/bin/env bash
# Moves an EDB-Sport/fitlife issue's card to a column on the FitLife board (org project 7) by hand (#691).
# Adds the issue to the board first if it isn't on it. METHODOLOGY §2.2: the board's automations only move cards
# when a PR opens and when a PR or issue closes.
# Usage: tools/dev/board.sh <issue-number> "To Do" | "In Progress" | "Review"
#   ("Done" is left to the board's own automation: PR merged / issue closed; asking for it exits 2.)
# Needs: gh (or gh.exe on WSL; set GH to override, the test stubs it) logged in with the project scope:
#   gh auth refresh -s project
# Needs no jq: gh's own --jq does the filtering. Tests: tools/dev/board.test.sh
set -euo pipefail

OWNER=EDB-Sport
REPO=EDB-Sport/fitlife
PROJECT_NUMBER=7
PROJECT_ID=PVT_kwDOE1BMEs4Bs1jo
STATUS_FIELD_ID=PVTSSF_lADOE1BMEs4Bs1jozhrBxUw
TO_DO_OPTION=19acc3ab
IN_PROGRESS_OPTION=1301f667
REVIEW_OPTION=c569c303

GH=${GH:-$(command -v gh || command -v gh.exe)}

if [ $# -ne 2 ]; then
  echo "usage: tools/dev/board.sh <issue-number> \"To Do\" | \"In Progress\" | \"Review\"" >&2
  exit 2
fi
issue=$1
status=$2
if [[ ! $issue =~ ^[0-9]+$ ]]; then
  echo "usage: tools/dev/board.sh <issue-number> \"To Do\" | \"In Progress\" | \"Review\"" >&2
  exit 2
fi

case "$status" in
  "To Do")       option=$TO_DO_OPTION ;;
  "In Progress") option=$IN_PROGRESS_OPTION ;;
  "Review")      option=$REVIEW_OPTION ;;
  "Done")        echo "Done is set by the board's automation (PR merged / issue closed); not moving by hand." >&2; exit 2 ;;
  *)             echo "unknown status: $status (To Do, In Progress, Review)" >&2; exit 2 ;;
esac

# Find the card through the issue (a few GraphQL points), not by listing the board (~500 points).
item=$("$GH" api graphql -F n="$issue" -f o="$OWNER" -f r="${REPO#*/}" -f query='
  query($o:String!,$r:String!,$n:Int!){repository(owner:$o,name:$r){issue(number:$n){
    projectItems(first:10){nodes{id project{number}}}}}}' \
  --jq ".data.repository.issue.projectItems.nodes[] | select(.project.number == $PROJECT_NUMBER) | .id" | tr -d '\r')

if [ -z "$item" ]; then
  item=$("$GH" project item-add "$PROJECT_NUMBER" --owner "$OWNER" \
    --url "https://github.com/$REPO/issues/$issue" --format json --jq .id | tr -d '\r')
fi

"$GH" project item-edit --id "$item" --project-id "$PROJECT_ID" \
  --field-id "$STATUS_FIELD_ID" --single-select-option-id "$option" >/dev/null
echo "#$issue -> $status"
