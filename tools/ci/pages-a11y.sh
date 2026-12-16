#!/usr/bin/env bash
# The accessibility check of the GitHub Pages site (#1363): axe-core in jsdom on each page, and every table has a
# caption (tools/ci/pages-a11y/check.mjs). Installs the pinned packages of tools/ci/pages-a11y/package-lock.json
# with npm ci the first time. Not a required check: reports-pages.yml runs it with continue-on-error.
# Usage: tools/ci/pages-a11y.sh <page.html>...   exit 0 = no finding, 1 = a finding, 2 = usage
set -euo pipefail

if [ $# -eq 0 ]; then
  echo "usage: tools/ci/pages-a11y.sh <page.html>..." >&2
  exit 2
fi
for page in "$@"; do
  [ -f "$page" ] || { echo "FAIL  $page: no such page" >&2; exit 1; }
done

dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)/pages-a11y"
if [ ! -d "$dir/node_modules/axe-core" ] || [ ! -d "$dir/node_modules/jsdom" ]; then
  npm ci --prefix "$dir" --ignore-scripts --no-audit --no-fund --silent >&2
fi
exec node "$dir/check.mjs" "$@"
