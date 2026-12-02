#!/usr/bin/env bash
# Acceptance check for #1007: MongoDB runs with a capped WiredTiger cache and a memory limit, so a
# compose stack or a test run can't grow into the host's RAM and stall the machine.
#
# Run it from anywhere in the repo:  deploy/compose/mongodb-cache.test.sh
# Needs nothing but the repo. It reads infrastructure.yml; it starts nothing.
#
# Checks:
#   1. mongodb starts mongod with --wiredTigerCacheSizeGB 0.25
#   2. mongodb has mem_limit: 512m
set -euo pipefail

ROOT=$(git rev-parse --show-toplevel)
COMPOSE_DIR=$ROOT/deploy/compose

failures=0
fail() {
  failures=$((failures + 1))
  printf 'FAIL: %s\n' "$*" >&2
}
ok() { printf 'ok: %s\n' "$*"; }

# service <file> <name>: the service's block, from its "  <name>:" line to the next service or top-level key
service() {
  awk -v name="  $2:" '$0 == name { inside = 1; print; next }
                       inside && /^  [a-z][a-z0-9-]*:$/ { exit }
                       inside && /^[a-z]/ { exit }
                       inside { print }' "$1"
}

mongodb=$(service "$COMPOSE_DIR/infrastructure.yml" mongodb)
if [[ -z "$mongodb" ]]; then
  fail "infrastructure.yml has no mongodb service"
else
  ok "infrastructure.yml has a mongodb service"
fi
# A commented-out setting must not pass: check only the lines that configure the service.
settings=$(grep -v '^ *#' <<<"$mongodb")
if grep -qE -- '--wiredTigerCacheSizeGB[", ]+0\.25' <<<"$settings"; then
  ok "mongod starts with --wiredTigerCacheSizeGB 0.25"
else
  fail "mongod does not start with --wiredTigerCacheSizeGB 0.25"
fi
if grep -qF -- "mem_limit: 512m" <<<"$settings"; then
  ok "the mongodb container has mem_limit: 512m"
else
  fail "the mongodb container has no mem_limit: 512m"
fi

if (( failures > 0 )); then
  printf '%d check(s) failed\n' "$failures" >&2
  exit 1
fi
echo "all mongodb cache checks passed"
