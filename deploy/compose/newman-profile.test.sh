#!/usr/bin/env bash
# Acceptance check for #724: `docker compose run --rm newman` runs the smoke collection against the local stack
# and writes its HTML report to a folder the status page links.
#
# Run it from anywhere in the repo:  deploy/compose/newman-profile.test.sh
# Needs nothing but the repo. It reads compose.yaml, services.yml and the api-tests workflow; it starts nothing.
#
# Checks:
#   1. compose.yaml has a `newman` service under the profile `newman`, so `docker compose up` doesn't start it
#   2. it mounts tests/postman read-only and runs the smoke collection with the local environment
#   3. it reaches the stack through the gateway on the compose network, not localhost
#   4. it writes the HTML report to status/newman/ on the host, under the name tools/ci/api-tests.sh gives it, and not
#      to newman-reports/, which api-tests.sh writes (a folder compose creates is root's on Linux)
#   5. its image is pinned, and Newman and htmlextra are the versions CI installs (.github/workflows/api-tests.yml)
#   6. member-portal mounts status/ read-only and is told the report's path
#   7. the report leaves out headers and bodies, so no password or token is in it (#952)
set -euo pipefail

ROOT=$(git rev-parse --show-toplevel)
COMPOSE_DIR=$ROOT/deploy/compose
API_TESTS=$ROOT/.github/workflows/api-tests.yml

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

# has <description> <block> <fixed text>
has() {
  if grep -qF -- "$3" <<<"$2"; then ok "$1"; else fail "$1: '$3' not found"; fi
}

newman=$(service "$COMPOSE_DIR/compose.yaml" newman)
if [[ -z "$newman" ]]; then
  fail "compose.yaml has no newman service"
else
  ok "compose.yaml has a newman service"
fi

# 1. Only on demand
has "the newman service is under the profile newman" "$newman" "profiles: [newman]"

# 2. The smoke collection and the local environment, read-only
has "tests/postman is mounted read-only" "$newman" "../../tests/postman:/etc/postman:ro"
has "it runs the smoke collection" "$newman" "/etc/postman/smoke/thin-slice.postman_collection.json"
has "with the local environment" "$newman" "/etc/postman/environments/local.postman_environment.json"

# 3. localhost inside the container is the container itself
has "baseUrl is the gateway on the compose network" "$newman" "baseUrl=http://gateway:80"

# 4. The report on the host, named like CI's (smoke-thin-slice.html)
has "status/newman/ is mounted out" "$newman" "../../status/newman:/reports"
if grep -qF "newman-reports" <<<"$(grep -v '^ *#' <<<"$newman")"; then fail "the newman service mounts newman-reports/, which api-tests.sh writes"; else ok "newman-reports/ is left to api-tests.sh"; fi
has "the HTML report goes to /reports/smoke-thin-slice.html" "$newman" "--reporter-htmlextra-export /reports/smoke-thin-slice.html"

# 5. Pinned, and the same Newman as CI
if grep -qE '^    image: [^:]+:[0-9][^ ]*$' <<<"$newman" && ! grep -q ':latest' <<<"$newman"; then
  ok "the image is pinned to a version"
else
  fail "the newman service's image is not pinned to a version"
fi
for package in newman newman-reporter-htmlextra; do
  version=$(grep -oE "$package@[0-9.]+" "$API_TESTS" | head -1)
  if [[ -z "$version" ]]; then
    fail "$API_TESTS pins no $package version"
  else
    has "$package is $version, as in CI" "$newman" "$version"
  fi
done

# 6. The status page links the report
portal=$(service "$COMPOSE_DIR/services.yml" member-portal)
has "member-portal mounts status/ read-only" "$portal" "../../status:/app/status:ro"
has "member-portal is told the report's path" "$portal" "DevTools__NewmanReportPath: /app/status/newman/smoke-thin-slice.html"

# 7. The status page serves the report without a log-in, so it leaves out what holds the run's secrets (#952): the
# log-in's password is a request body, its token a response body, and the bearer token an Authorization header
has "the report leaves out request and response headers and bodies" "$newman" "--reporter-htmlextra-skipSensitiveData"

if (( failures > 0 )); then
  printf '%d check(s) failed\n' "$failures" >&2
  exit 1
fi
echo "all newman profile checks passed"
