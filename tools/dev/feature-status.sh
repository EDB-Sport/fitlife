#!/usr/bin/env bash
# feature-status.sh: writes status/features.json for the status page's feature progress section (#723): one entry
# per milestone, with its title, its open and closed issue counts, and its open issues (number and title), from gh.
# The open issues without a milestone, if there are any, come last as the entry "Uden milestone" (closed 0, #821).
# The file is generated, never committed (status/ is in .gitignore); without it the page says "ikke genereret".
# Usage: tools/dev/feature-status.sh
# Needs gh (as gh or gh.exe; GH names another one, the test stubs it) and jq. FEATURE_STATUS_OUT names another
# output file (the test's fixture). Tests: tools/dev/feature-status.test.sh
set -euo pipefail

usage() {
  echo "usage: tools/dev/feature-status.sh   (needs gh or gh.exe, and jq; writes status/features.json)" >&2
}

gh_cmd=${GH:-$(command -v gh || command -v gh.exe || true)}
if [ -z "$gh_cmd" ]; then
  usage
  exit 2
fi
if ! command -v jq >/dev/null 2>&1; then
  usage
  exit 2
fi

root=$(git -C "$(dirname "$0")" rev-parse --show-toplevel) || exit 2
out=${FEATURE_STATUS_OUT:-$root/status/features.json}
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT

# The milestone objects carry the counts; the open issues carry the numbers and titles, grouped by milestone. The
# ones without a milestone have no object to count them, so their entry counts the list itself.
"$gh_cmd" api "repos/EDB-Sport/fitlife/milestones?state=all&per_page=100" >"$tmp/milestones.json"
"$gh_cmd" issue list -R EDB-Sport/fitlife --state open --limit 1000 --json number,title,milestone >"$tmp/issues.json"

jq -n --slurpfile milestones "$tmp/milestones.json" --slurpfile issues "$tmp/issues.json" '
  def listed(condition): [$issues[0][] | select(condition) | {number: .number, title: .title}];
  listed(.milestone == null) as $loose
  | {
      milestones: (
        [
          $milestones[0][] | . as $milestone | {
            title: .title,
            open: .open_issues,
            closed: .closed_issues,
            issues: listed(.milestone.title == $milestone.title)
          }
        ]
        + if $loose == [] then []
          else [{title: "Uden milestone", open: ($loose | length), closed: 0, issues: $loose}]
          end
      )
    }
' >"$tmp/features.json"

# The file appears whole: the page reads it, and never a half-written one.
mkdir -p "$(dirname "$out")"
mv "$tmp/features.json" "$out"
echo "wrote $out"
