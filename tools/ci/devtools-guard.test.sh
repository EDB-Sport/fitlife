#!/usr/bin/env bash
# Tests for tools/ci/devtools-guard.sh (#713): DevTools:Enabled never reaches Azure, and compose sets it on
# member-portal only; in Azure a demo password reaches Identity's seed settings only (#718). Fixtures stand in for
# deploy/azure and services.yml; the last case runs it on this repo.
# Usage: tools/ci/devtools-guard.test.sh   (exit 0 = every case passes)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

here=$(cd "$(dirname "$0")" && pwd)
script="$here/devtools-guard.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
failures=0

# fixture <name> <azure file content>: a tree whose compose file sets the setting on member-portal only
fixture() {
  mkdir -p "$work/$1/deploy/azure" "$work/$1/deploy/compose"
  printf 'services:\n  member-portal:\n    environment:\n      DevTools__Enabled: "true"\n' \
    >"$work/$1/deploy/compose/services.yml"
  if [ -n "${2-}" ]; then printf '%s\n' "$2" >"$work/$1/deploy/azure/main.bicep"; fi
}

# expect_guard <case> <want exit> <output pattern> <fixture>
expect_guard() {
  local out code
  out=$(DEPLOY_AZURE_DIR="$work/$4/deploy/azure" SERVICES_YML="$work/$4/deploy/compose/services.yml" \
    "$script" 2>&1)
  code=$?
  if [ "$code" -eq "$2" ] && grep -qE -- "$3" <<<"$out"; then
    pass "$1"
  else
    fail "$1 (want exit $2 and output matching: $3; got exit $code)"
    sed 's/^/      /' <<<"$out"
  fi
}

fixture clean
expect_guard "a clean tree passes" 0 "devtools-guard: ok" clean

fixture azure-dev-tools "param devTools = 'true'"
expect_guard "Azure mentioning DevTools fails, whatever the case" 1 "deploy/azure/.*[Dd]ev[Tt]ools" azure-dev-tools

fixture azure-spaced "// Dev Tools are local only"
expect_guard "Azure mentioning Dev Tools fails too" 1 "deploy/azure/.*Dev Tools" azure-spaced

fixture other-service
printf 'services:\n  booking-svc:\n    environment:\n      DevTools__Enabled: "true"\n  member-portal:\n    environment:\n      DevTools__Enabled: "true"\n' \
  >"$work/other-service/deploy/compose/services.yml"
expect_guard "the setting on another service fails" 1 "booking-svc" other-service

fixture list-form
printf 'services:\n  booking-svc:\n    environment:\n      - DevTools__Enabled=true\n  member-portal:\n    environment:\n      DevTools__Enabled: "true"\n' \
  >"$work/list-form/deploy/compose/services.yml"
expect_guard "the list-form setting on another service fails too" 1 "booking-svc" list-form

fixture missing
printf 'services:\n  member-portal:\n    environment:\n      Gateway__BaseUrl: http://gateway:80\n' \
  >"$work/missing/deploy/compose/services.yml"
expect_guard "member-portal without the setting fails" 1 "member-portal.*DevTools" missing

fixture off
printf 'services:\n  member-portal:\n    environment:\n      DevTools__Enabled: "false"\n' \
  >"$work/off/deploy/compose/services.yml"
expect_guard "the setting off in compose fails" 1 'must be "true"' off

fixture inline-comment
printf 'services:\n  member-portal:\n    environment:\n      DevTools__Enabled: "true" # only in the local stack\n' \
  >"$work/inline-comment/deploy/compose/services.yml"
expect_guard "an inline comment after the value does not count" 0 "devtools-guard: ok" inline-comment

fixture comment
printf 'services:\n  member-portal:\n    environment:\n      DevTools__Enabled: "true"\n  booking-svc:\n    environment:\n      # DevTools__Enabled: "true" is only for the portal\n      Gateway__BaseUrl: http://gateway:80\n' \
  >"$work/comment/deploy/compose/services.yml"
expect_guard "a commented mention on another service does not count" 0 "devtools-guard: ok" comment

# The demo log-in's passwords stay local (#718): in Azure only Identity's Seed__ settings get a demo password
fixture azure-seed "$(printf "name: 'Seed__AdminPassword'\nsecureValue: demoAdminPassword")"
expect_guard "Identity's seed getting a demo password passes" 0 "devtools-guard: ok" azure-seed

fixture azure-portal-password "$(printf "name: 'Seed__AdminPassword'\nsecureValue: demoAdminPassword\nname: 'Demo__Password'\nsecureValue: demoAdminPassword")"
expect_guard "another setting getting a demo password fails" 1 "main.bicep:4: .*'Demo__Password'" azure-portal-password

fixture azure-plain-value "$(printf "name: 'Gateway__BaseUrl'\nvalue: demoMedlemPassword")"
expect_guard "a demo password as a plain value fails too" 1 "main.bicep:2: .*'Gateway__BaseUrl'" azure-plain-value

fixture azure-one-line "{ name: 'Demo__Password', secureValue: demoAdminPassword }"
expect_guard "another setting on one line getting a demo password fails" 1 "main.bicep:1: .*'Demo__Password'" azure-one-line

fixture azure-seed-one-line "{ name: 'Seed__AdminPassword', secureValue: demoAdminPassword }"
expect_guard "Identity's seed on one line getting a demo password passes" 0 "devtools-guard: ok" azure-seed-one-line

fixture azure-commented-password "$(printf "name: 'Gateway__BaseUrl'\n// value: demoTraenerPassword")"
expect_guard "a commented demo password does not count" 0 "devtools-guard: ok" azure-commented-password

out=$("$script" 2>&1)
code=$?
if [ "$code" -eq 0 ] && grep -qE 'devtools-guard: ok' <<<"$out"; then
  echo "PASS  this repo passes"
else
  echo "FAIL  this repo (exit $code)"
  sed 's/^/      /' <<<"$out"
  failures=$((failures + 1))
fi

if [ "$failures" -gt 0 ]; then
  echo "$failures case(s) failed"
  exit 1
fi
echo "all checks passed"
