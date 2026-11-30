#!/usr/bin/env bash
# Sets the category label of a pull request from the prefix of its title (#652).
# The one table below maps the prefix of the title to a label that exists in the repo today. The prefix is the
# text before the first ":" (the whole title when it has none), trimmed and compared lowercased; a table entry
# also matches when the title continues after it with a space or "/", so "Release v0.1.0", "Hotfix BookingService
# 0.1.1:" and "Booking API:" match as well as "Release:" and "Booking:". The longest matching entry wins. An
# unknown prefix adds no label and is not an error. On a title edit, OLD_TITLE brings the previous title, and the
# label of its prefix is removed when the prefix changed, so the old category label is replaced and a label that
# only the title set is not left behind.
# Only labels that exist in the repo are in the table; a category whose label does not exist is a proposal to the
# owner, never created here ("release" exists because the owner created it, #652).
# "tests-modified" and "contract-change" are not in the table on purpose: tools/ci/diff-scan.sh sets them from
# the diff, and a title edit removing one would hide what the label is for (review of #690).
# Usage: tools/ci/pr-label.sh [--dry-run]
#   PR_TITLE     the pull request title (required)
#   OLD_TITLE    the previous title when the edit changed it (optional)
#   PR_NUMBER, REPO, GH_TOKEN   to apply the labels through gh
#   --dry-run    prints "add <label>"/"remove <label>" per change and applies nothing
# Tests: tools/ci/pr-label.test.sh
set -uo pipefail

dry_run=0
if [ $# -gt 0 ]; then
  case $1 in
    --dry-run) dry_run=1 ;;
    *)
      echo "usage: tools/ci/pr-label.sh [--dry-run]" >&2
      exit 2
      ;;
  esac
fi

# The one table: prefix|label. The prefixes are the title prefixes the repo uses today (the last 300 PR titles,
# #652); the labels are the ones that exist today. Keep the labels identical to what `gh label list` shows.
table='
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
ci.yml|github_actions
release.yml|github_actions
build(deps)|dependencies
Dependabot|dependencies
Refactor|refactor
Azure|setup
Docker|docker
Dockerfiles|docker
Fix|bug
Release|release
Hotfix|release
Back-merge release|release
'
# The prefixes and labels are matched in lowercase; the table above stays readable.
lower_table=$(printf '%s\n' "$table" | tr '[:upper:]' '[:lower:]')

# label_for <title>: the label of the title's prefix, or nothing
label_for() {
  local prefix entry_prefix entry_label matched best='' best_len=0
  prefix=$(printf '%s' "${1%%:*}" | sed -e 's/^[[:space:]]*//' -e 's/[[:space:]]*$//' | tr '[:upper:]' '[:lower:]')
  [ -n "$prefix" ] || return 0
  while IFS='|' read -r entry_prefix entry_label; do
    [ -n "$entry_prefix" ] || continue
    matched=0
    if [ "$prefix" = "$entry_prefix" ]; then
      matched=1
    else
      case $prefix in
        "$entry_prefix"/* | "$entry_prefix"[[:space:]]*) matched=1 ;;
      esac
    fi
    if [ "$matched" -eq 1 ] && [ "${#entry_prefix}" -gt "$best_len" ]; then
      best=$entry_label
      best_len=${#entry_prefix}
    fi
  done <<< "$lower_table"
  printf '%s' "$best"
}

title=${PR_TITLE-}
old_title=${OLD_TITLE-}
new_label=$(label_for "$title")
old_label=''
if [ -n "$old_title" ]; then
  old_label=$(label_for "$old_title")
fi
# The same label before and after the edit is not a replacement.
if [ "$old_label" = "$new_label" ]; then
  old_label=''
fi

if [ "$dry_run" -eq 1 ]; then
  if [ -n "$old_label" ]; then
    echo "remove $old_label"
  fi
  if [ -n "$new_label" ]; then
    echo "add $new_label"
  fi
  exit 0
fi

if [ -z "$new_label" ] && [ -z "$old_label" ]; then
  echo "pr-label: no category label for this title"
  exit 0
fi
if [ -z "${PR_NUMBER-}" ] || [ -z "${REPO-}" ] || [ -z "${GH_TOKEN-}" ]; then
  echo "pr-label: PR_NUMBER, REPO and GH_TOKEN are needed to apply a label" >&2
  exit 2
fi

args=()
if [ -n "$old_label" ]; then
  args+=(--remove-label "$old_label")
fi
if [ -n "$new_label" ]; then
  args+=(--add-label "$new_label")
fi
echo "pr-label: $REPO#$PR_NUMBER ${args[*]}"
gh pr edit "$PR_NUMBER" -R "$REPO" "${args[@]}"
