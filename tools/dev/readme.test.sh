#!/usr/bin/env bash
# Checks that tools/dev/README.md lists every script in tools/dev/ (issue #693): a *.sh added without its
# line fails ci-scripts, so the list cannot fall behind the folder.
# Usage: tools/dev/readme.test.sh   (from the repo root, or anywhere in the repo; exit 0 = pass)
set -uo pipefail

cd "$(git -C "$(dirname "$0")" rev-parse --show-toplevel)" || exit 2
readme=tools/dev/README.md
failures=0

expect() { # expect <label> <condition exit status>
  if [ "$2" -eq 0 ]; then
    echo "PASS  $1"
  else
    echo "FAIL  $1"
    failures=$((failures + 1))
  fi
}

# listed <path>: the README has a line of its own for the script: a table row, a list item or a numbered
# item whose first word is the path (backticks aside). A mention inside another line does not count.
listed() {
  local path=$1 line
  while IFS= read -r line; do
    line=${line//\`/}
    line=${line#"${line%%[![:space:]]*}"}
    case $line in
      "| $path "* | "- $path "* | "* $path "* | "1. $path "* | "1) $path "*) return 0 ;;
    esac
  done <"$readme"
  return 1
}

[ -f "$readme" ]
expect "$readme exists" $?

if [ -f "$readme" ]; then
  for script in tools/dev/*.sh; do
    listed "$script"
    expect "$script has a line in $readme" $?
  done
fi

if [ "$failures" -eq 0 ]; then echo "All readme checks passed."; else echo "$failures check(s) failed."; fi
exit $((failures > 0))
