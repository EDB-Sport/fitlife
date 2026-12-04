#!/usr/bin/env bash
# Checks tdd-check.yml's NuGet cache (#1226): every actions/setup-dotnet step sets `cache: true` and a
# `cache-dependency-path` that matches every committed packages.lock.json. setup-dotnet v6.1.0 hashes the lock files
# into the cache key and, with no lock file in the repo root, throws unless cache-dependency-path names them; this
# repo keeps one lock file next to each project (Directory.Build.props, RestorePackagesWithLockFile).
# Usage: tools/ci/tdd-check-workflow.test.sh   (from anywhere in the repo; exit 0 = all pass)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

cd "$(git -C "$(dirname "$0")" rev-parse --show-toplevel)" || exit 2

workflow=.github/workflows/tdd-check.yml
[ -f "$workflow" ] || { echo "FAIL  $workflow is missing"; exit 1; }

failures=0

# The workflow without its comment lines.
code=$(grep -v '^[[:space:]]*#' "$workflow")

# One line per setup-dotnet step: "<uses line>|<cache>|<cache-dependency-path>", read from the step's own lines.
steps=$(awk '
  function flush() { if (on) print uses "|" cache "|" path; on = 0 }
  /^[[:space:]]*- / { flush() }
  /^[[:space:]]*(- )?uses:[[:space:]]*actions\/setup-dotnet@/ { on = 1; uses = $0; cache = ""; path = "" }
  on && /^[[:space:]]+cache:/ { cache = $0; sub(/^[[:space:]]+cache:[[:space:]]*/, "", cache) }
  on && /^[[:space:]]+cache-dependency-path:/ { path = $0; sub(/^[[:space:]]+cache-dependency-path:[[:space:]]*/, "", path) }
  /^[^[:space:]]/ { flush() }
  END { flush() }
' <<<"$code")

expect "the workflow has a setup-dotnet step" test -n "$steps"

# The lock files the cache key must cover.
locks=$(git ls-files '*packages.lock.json' | sort)
expect "the repo commits packages.lock.json files" test -n "$locks"

# The committed files a cache-dependency-path glob matches; git's glob pathspec reads ** as setup-dotnet's glob does.
matches() {
  [ -n "$1" ] && git ls-files -- ":(glob)$1" | sort
}

while IFS='|' read -r uses cache path; do
  [ -n "$uses" ] || continue
  expect "setup-dotnet stays SHA-pinned: $uses" grep -qE '@[0-9a-f]{40}([[:space:]]|$)' <<<"$uses"
  expect "setup-dotnet has cache: true" test "$cache" = true
  expect "setup-dotnet has a cache-dependency-path" test -n "$path"
  path=${path%\"}; path=${path#\"}; path=${path%\'}; path=${path#\'}
  expect "cache-dependency-path ($path) matches every committed packages.lock.json" \
    test "$(matches "$path")" = "$locks"
done <<<"$steps"

# A PR that changes no code restores nothing, and setup-dotnet's cache post step fails on a missing folder (#1302).
expect "the workflow creates the NuGet folder" grep -qE '^[[:space:]]+(- )?run:[[:space:]]+mkdir -p "\$HOME/\.nuget/packages"$' <<<"$code"

expect "the job is still named tdd-check" grep -qE '^  tdd-check:' <<<"$code"

exit $((failures > 0))
