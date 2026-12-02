#!/usr/bin/env bash
# Acceptance check for #1009: the light stack leaves out loki, grafana and mock-server, which sit behind the
# compose profile `full`; a plain `docker compose up` still starts the full stack, as CI and api-tests expect.
#
# Run it from anywhere in the repo:  deploy/compose/light-profile.test.sh
# Needs nothing but the repo. It reads deploy/compose/*.yml and .env.example; it starts nothing.
#
# Checks:
#   1. loki and grafana (monitoring.yml) and mock-server (infrastructure.yml) are in the profile `full`
#   2. vault is NOT in a profile: identity, booking, membership and notification read their secrets from Vault
#      at startup (Program.cs and VaultConfigurationExtensions), so no stack starts without it (#1009)
#   3. the profiled services are exactly those four: no other service gains or loses a profile by accident;
#      newman stays under `newman`, because `docker compose run --rm newman` targets it (#724)
#   4. .env.example enables `full`, so plain `docker compose up` is still the full stack and CI is unchanged
#   5. README.md documents the light run with the same command
set -euo pipefail

ROOT=$(git rev-parse --show-toplevel)
COMPOSE_DIR=$ROOT/deploy/compose
ENV_FILE=$COMPOSE_DIR/.env.example
README=$COMPOSE_DIR/README.md

failures=0
fail() {
  failures=$((failures + 1))
  printf 'FAIL: %s\n' "$*" >&2
}
ok() { printf 'ok: %s\n' "$*"; }

# services <file>: the keys two spaces in under the top-level "services:" key; the next top-level key ends the block
services() {
  awk '/^[^[:space:]#]/ { in_services = /^services:/ }
       in_services && /^  [A-Za-z0-9_-]+:/ { sub(/:.*/, ""); print $1 }' "$1"
}

# service <file> <name>: the service's block, from its "  <name>:" line to the next service or top-level key
service() {
  awk -v name="  $2:" '$0 == name { inside = 1; print; next }
                       inside && /^  [a-z][a-z0-9-]*:$/ { exit }
                       inside && /^[a-z]/ { exit }
                       inside { print }' "$1"
}

# profile_line <file> <service>: the service's "    profiles:" line without a trailing comment, empty when it has none
profile_line() {
  service "$1" "$2" | grep -E '^    profiles:' | sed -E 's/[[:space:]]+#.*$//' || true
}

# 1. The optional containers are in `full`, exactly.
for pair in monitoring.yml:loki monitoring.yml:grafana infrastructure.yml:mock-server; do
  file=${pair%%:*} name=${pair#*:}
  line=$(profile_line "$COMPOSE_DIR/$file" "$name")
  if [[ $line == "    profiles: [full]" ]]; then
    ok "$file: $name is in the profile full"
  else
    fail "$file: $name is not in the profile full (its line: '${line:-<none>}')"
  fi
done

# 2. Vault stays in the always-on set.
if [[ -z $(profile_line "$COMPOSE_DIR/infrastructure.yml" vault) ]]; then
  ok "vault is not in a profile: the services cannot start without it (#1009)"
else
  fail "vault is in a profile, but identity, booking, membership and notification wait for it at startup"
fi

# 3. The profiled set is exact: a new service with a profile, or one that loses it, fails here.
profiled=$(
  for file in compose.yaml infrastructure.yml services.yml monitoring.yml; do
    while IFS= read -r name; do
      if [[ -n $(profile_line "$COMPOSE_DIR/$file" "$name") ]]; then printf '%s:%s\n' "$file" "$name"; fi
    done < <(services "$COMPOSE_DIR/$file")
  done | sort
)
expected=$(printf '%s\n' compose.yaml:newman infrastructure.yml:mock-server monitoring.yml:grafana monitoring.yml:loki | sort)
if [[ $profiled == "$expected" ]]; then
  ok "only loki, grafana, mock-server (full) and newman (newman) are in a profile"
else
  fail "the profiled services changed (< expected, > got):"$'\n'"$(diff <(echo "$expected") <(echo "$profiled") || true)"
fi
if [[ $(profile_line "$COMPOSE_DIR/compose.yaml" newman) == "    profiles: [newman]" ]]; then
  ok "compose.yaml: newman stays under the profile newman"
else
  fail "compose.yaml: newman is not under the profile newman (docker compose run --rm newman targets it)"
fi

# 4. Plain `docker compose up` is still the full stack: .env.example enables the profile.
if grep -qx 'COMPOSE_PROFILES=full' "$ENV_FILE"; then
  ok ".env.example enables the profile full, so a plain docker compose up is the full stack"
else
  fail ".env.example does not set COMPOSE_PROFILES=full: a plain docker compose up would start the light stack"
fi

# 5. The light run is documented with the command that selects it.
if grep -qF 'COMPOSE_PROFILES= docker compose up -d --wait' "$README"; then
  ok "README.md documents the light run (COMPOSE_PROFILES= docker compose up -d --wait)"
else
  fail "README.md doesn't document the light run with 'COMPOSE_PROFILES= docker compose up -d --wait'"
fi

if (( failures > 0 )); then
  printf '%d check(s) failed\n' "$failures" >&2
  exit 1
fi
echo "all light-profile checks passed"
