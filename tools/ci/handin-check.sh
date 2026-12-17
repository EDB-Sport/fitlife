#!/usr/bin/env bash
# The hand-in check (#707): is what the report points at in order? Three checks, one line each, `ok` or `FAIL`:
#   1. the URL on the "**Running:**" line of README.md answers /health over HTTPS, through the gateway (the first request
#      of the smoke collection in tests/postman/smoke/)
#   2. the tag v1.0.0 is on origin
#   3. the branch release/1.0.0 is on origin
# The hand-in on 18 December 2026 at 15:00 is a hard limit, so this is run by hand a few days before, not on the 17th, or
# by an agent when asked: never on a schedule and never against Azure by CI (no workflow runs it).
# Azure is not up all the time: under #651 a deploy stops itself after 30 minutes, and a sweep every 12 hours stops what
# is left. So the URL answers only in the window after a deploy that someone started, and when it does not answer the
# script says "start a deploy first" (how: deploy/azure/README.md). It never starts one.
# Usage: tools/ci/handin-check.sh [<README.md>]   (inside a clone, whose origin it asks; default README: the repo's)
#        exit 0 = every check ok, 1 = at least one FAIL, 2 = usage
set -uo pipefail

here=$(cd "$(dirname "$0")" && pwd)
readme=${1:-$(cd "$here/../.." && pwd)/README.md}
if [ $# -gt 1 ] || [ ! -f "$readme" ]; then
  echo "usage: tools/ci/handin-check.sh [<README.md>]" >&2
  exit 2
fi

status=0
ok() { printf 'ok    %s\n' "$*"; }
fail() {
  printf 'FAIL  %s\n' "$*"
  status=1
}

# 1. The first https URL on the Running line (the Danish reviewer README calls it **Live site:**), up to a space, a bracket, a parenthesis or a quote (a Markdown link works too)
url=$(grep -m 1 -E '^\*\*(Running|Live site):\*\*' "$readme" | grep -o 'https://[A-Za-z0-9._~:/?#@&+=%-]*' | head -n 1)
if [ -z "$url" ]; then
  fail "no https URL on the **Running:** or **Live site:** line of $readme"
elif curl --fail --silent --show-error --max-time 10 --output /dev/null "$url/health"; then
  ok "$url/health answers"
else
  fail "$url/health did not answer: start a deploy first (the group is only up in the 30 minutes after one, #651)"
fi

# 2 and 3. Origin has the tag and the branch. git ls-remote exits 2 when it finds no such ref and another code when origin
# cannot be asked. The full ref name is needed: a short pattern also matches bookingservice/v1.0.0 and hotfix/release/1.0.0.
on_origin() { # <what> <ref>
  local code
  git ls-remote --exit-code origin "$2" > /dev/null
  code=$?
  case $code in
    0) ok "$1 is on origin" ;;
    2) fail "$1 is not on origin" ;;
    *) fail "$1: could not ask origin (git exit $code)" ;;
  esac
}
on_origin "tag v1.0.0" refs/tags/v1.0.0
on_origin "branch release/1.0.0" refs/heads/release/1.0.0

exit "$status"
