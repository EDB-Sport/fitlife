#!/usr/bin/env bash
# Tests for tools/ci/check-sdk-pin.sh (#1018): the SDK global.json pins and every Dockerfile's dotnet/sdk tag name the
# same version. Fixture repos cover the passing and failing shapes; the last case checks this repo, so a PR that moves
# the pin in one place only fails here.
# Usage: tools/ci/check-sdk-pin.test.sh   (exit code 0 = every case passes)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../.." && pwd)
script="$here/check-sdk-pin.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
failures=0

# fixture <name> <global.json version, empty for none> [<path> <FROM line>]...: a repo with that global.json and those Dockerfiles
fixture() {
  local dir="$work/$1" version=$2
  shift 2
  mkdir -p "$dir"
  if [ -n "$version" ]; then
    printf '{\n  "sdk": {\n    "version": "%s",\n    "rollForward": "disable"\n  }\n}\n' "$version" >"$dir/global.json"
  else
    printf '{\n  "sdk": {\n    "rollForward": "disable"\n  }\n}\n' >"$dir/global.json"
  fi
  while [ $# -gt 0 ]; do
    mkdir -p "$dir/$(dirname "$1")"
    printf '# a comment\n%s\nWORKDIR /app\nFROM mcr.microsoft.com/dotnet/aspnet:10.0.7-alpine3.23 AS final\n' "$2" >"$dir/$1"
    shift 2
  done
  echo "$dir"
}

# check <want exit> <case> <repo> [<regex the output must match>]
check() {
  local want=$1 name=$2 repo=$3 pattern=${4-} out status
  out=$("$script" "$repo" 2>&1)
  status=$?
  if [ "$status" = "$want" ] && { [ -z "$pattern" ] || grep -qE -- "$pattern" <<<"$out"; }; then
    pass "$name"
  else
    fail "$name (exit $status, want $want${pattern:+, output matching $pattern})"
    test_report_tail output "$out"
  fi
}

same=$(fixture same 10.0.203 \
  src/A/Dockerfile 'FROM mcr.microsoft.com/dotnet/sdk:10.0.203-alpine3.23 AS build' \
  src/B/Dockerfile 'FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0.203 AS build')
check 0 "every Dockerfile's SDK tag names global.json's version: passes" "$same"

moved=$(fixture moved 10.0.204 \
  src/A/Dockerfile 'FROM mcr.microsoft.com/dotnet/sdk:10.0.204-alpine3.23 AS build' \
  src/B/Dockerfile 'FROM mcr.microsoft.com/dotnet/sdk:10.0.203-alpine3.23 AS build')
check 1 "the pin moved in global.json and one Dockerfile only: fails" "$moved"
check 1 "the failure names the Dockerfile, its line and both versions" "$moved" \
  'src/B/Dockerfile:2 .*10\.0\.203-alpine3\.23.*10\.0\.204'
if "$script" "$moved" 2>&1 | grep -q 'src/A/Dockerfile'; then
  fail "the Dockerfile that matches is not named as a failure"
else
  pass "the Dockerfile that matches is not named as a failure"
fi

floating=$(fixture floating 10.0.203 src/A/Dockerfile 'FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine AS build')
check 1 "a floating SDK tag (10.0-alpine): fails" "$floating"

prefix=$(fixture prefix 10.0.20 src/A/Dockerfile 'FROM mcr.microsoft.com/dotnet/sdk:10.0.203-alpine3.23 AS build')
check 1 "a tag that only starts with the pinned version (10.0.20 vs 10.0.203): fails" "$prefix"

lower=$(fixture lower 10.0.203 src/A/Dockerfile 'from mcr.microsoft.com/dotnet/sdk:10.0.204 as build')
check 1 "a lower-case FROM line is checked too" "$lower"

named=$(fixture named 10.0.203 deploy/x/tools.Dockerfile 'FROM mcr.microsoft.com/dotnet/sdk:10.0.204 AS build')
check 1 "a <name>.Dockerfile outside src/ is checked too" "$named"

no_version=$(fixture no-version '' src/A/Dockerfile 'FROM mcr.microsoft.com/dotnet/sdk:10.0.203 AS build')
check 2 "global.json without sdk.version: exit 2" "$no_version" 'global\.json'

check 2 "no global.json at all: exit 2" "$work/does-not-exist"

check 0 "this repo: every Dockerfile's SDK tag names global.json's version" "$root"

[ "$failures" -eq 0 ] || exit 1
