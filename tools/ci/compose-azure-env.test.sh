#!/usr/bin/env bash
# Tests for tools/ci/compose-azure-env.sh (issue #524): every environment key a service has in compose is in its Azure
# container too, or on the script's local-only list. Fixture files, no Docker.
# Usage: tools/ci/compose-azure-env.test.sh   (exit code 0 = every case passes; needs python3)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
test_report_needs_python3
set -uo pipefail

here=$(cd "$(dirname "$0")" && pwd)
script="$here/compose-azure-env.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
failures=0

check() { # check <description> <command...>
  if "${@:2}"; then
    echo "PASS  $1"
  else
    echo "FAIL  $1"
    echo "      ran: ${*:2}"
    sed 's/^/      out: /' <<<"$out"
    failures=$((failures + 1))
  fi
}
has() { grep -qF -- "$1" <<<"$out"; }
lacks() { ! grep -qF -- "$1" <<<"$out"; }

# compose <booking-svc keys...>: a services.yml with a gateway, booking-svc with those keys, membership-svc with the keys
# in $membership_keys, and identity-svc (not in Azure)
membership_keys="Vault__Address Vault__Token"
compose() {
  {
    echo "services:"
    echo "  gateway:"
    echo "    image: nginx:1.30.7-alpine"
    echo "    environment:"
    echo "      BOOKING_URL: \${BOOKING_URL:-http://booking-svc:8080}"
    echo "  booking-svc:"
    echo "    environment:"
    for key in "$@"; do echo "      $key: x # a comment"; done
    echo "    healthcheck:"
    echo "      test: [\"CMD\", \"true\"]"
    echo "  membership-svc:"
    echo "    environment:"
    for key in $membership_keys; do echo "      $key: x"; done
    echo "  identity-svc:"
    echo "    environment:"
    echo "      Only__InCompose: x"
  } >"$work/services.yml"
}

# The form of deploy/azure/modules/containers.bicep: one container per entry of services (main.bicepparam), with the
# settings every service shares and its own in serviceSettings.
cat >"$work/containers.bicep" <<'BICEP'
var serviceSettings = {
  booking: [
    {
      name: 'Membership__BaseUrl' // a comment
      value: 'http://127.0.0.1:5002'
    }
  ]
  membership: []
}

var containerDefinitions = [
  {
    name: 'nginx'
    properties: {
      environmentVariables: [
        {
          name: 'BOOKING_URL'
          value: 'http://127.0.0.1:5001'
        }
      ]
      volumeMounts: [
        {
          name: 'nginx-templates'
        }
      ]
    }
  }
]

var serviceContainers = [
  for service in services: {
    name: '${service.context}-svc'
    properties: {
      environmentVariables: concat(
        [
          {
            name: 'Vault__Address'
            value: 'http://127.0.0.1:8200'
          }
          {
            name: 'Vault__Token'
            secureValue: vaultRootToken
          }
        ],
        serviceSettings[service.context]
      )
    }
  }
]
BICEP
cat >"$work/main.bicepparam" <<'PARAM'
param services = [
  {
    context: 'booking'
    image: 'albertarnason/bookingservice'
  }
  {
    context: 'membership'
    image: 'albertarnason/membershipservice'
  }
]
PARAM

# run [local-only list]: runs the script on the fixtures; sets out and status
run() {
  out=$(COMPOSE_AZURE_LOCAL_ONLY="${1-}" "$script" "$work/services.yml" "$work/containers.bicep" "$work/main.bicepparam" 2>&1)
  status=$?
}

compose Vault__Address Vault__Token
run ""
check "a key in both passes" test "$status" = 0
check "the gateway is compared with the nginx container" has "gateway (Azure: nginx)"
check "each entry of services in main.bicepparam is a container" has "booking-svc (Azure: booking-svc)"
check "a second entry of services is a container too" has "membership-svc (Azure: membership-svc)"
check "a service with no Azure container is skipped and named" has "identity-svc: no container in Azure, skipped"

compose Vault__Address Vault__Token MongoDb__Host
run ""
check "a key the Azure container lacks fails" test "$status" != 0
check "the failure names the service and the key" has "FAIL booking-svc: MongoDb__Host is in compose but not in Azure's booking-svc container"
check "the failure says how to fix it" has "add it to deploy/azure/modules/containers.bicep, or to the local-only list"

run "booking-svc:MongoDb__* #519: not in Azure yet"
check "the same key on the local-only list passes" test "$status" = 0
check "a local-only key is named with its reason" has "local only: booking-svc MongoDb__Host (#519: not in Azure yet)"

run "*:MongoDb__Host the same for every service"
check "a local-only entry for every service (*) passes" test "$status" = 0

run "membership-svc:MongoDb__Host another service"
check "a local-only entry of another service doesn't cover this one" test "$status" != 0

compose Vault__Address Vault__Token Membership__BaseUrl
run ""
check "a service's own settings in serviceSettings are in its container" test "$status" = 0

membership_keys="Vault__Address Vault__Token Membership__BaseUrl"
compose Vault__Address Vault__Token
run ""
check "another service's settings in serviceSettings are not" has "FAIL membership-svc: Membership__BaseUrl is in compose but not in Azure's membership-svc container"
membership_keys="Vault__Address Vault__Token"

compose Vault__Address Vault__Token
run "booking-svc:Seed__Enabled #386"
check "a local-only entry that matches no compose key fails, so the list can't go stale" test "$status" != 0
check "the stale entry is named" has "FAIL local-only entry booking-svc:Seed__Enabled matches no compose key"

# A service can merge a shared block from a top-level anchor with a YAML merge key (#1076). The block's keys are the
# service's keys: compared like a literal one, and counted. `<<: [*a, *b]` merges several, the sequence form.
cat >"$work/anchored.yml" <<'YAML'
x-vault-env: &vault-env
  Vault__Address: http://vault:8200
  Vault__Token: ${VAULT_DEV_ROOT_TOKEN:?set it in deploy/compose/.env}

x-booking-env: &booking-env
  Membership__BaseUrl: http://membership-svc:8080

services:
  booking-svc:
    environment:
      <<: [*vault-env, *booking-env]
      Seed__Enabled: "true"
  membership-svc:
    environment:
      <<: *vault-env
YAML
out=$(COMPOSE_AZURE_LOCAL_ONLY="booking-svc:Seed__Enabled #255" "$script" "$work/anchored.yml" "$work/containers.bicep" "$work/main.bicepparam" 2>&1)
status=$?
check "an environment merged from an anchor passes, key by key" test "$status" = 0
check "a merge of several anchors is counted (literal keys too)" has "booking-svc (Azure: booking-svc): 4 compose keys"
check "a single merge key is counted" has "membership-svc (Azure: membership-svc): 2 compose keys"
cat >"$work/anchored-missing.yml" <<'YAML'
x-mongodb-env: &mongodb-env
  MongoDb__Host: mongodb

services:
  booking-svc:
    environment:
      <<: *mongodb-env
YAML
out=$(COMPOSE_AZURE_LOCAL_ONLY="" "$script" "$work/anchored-missing.yml" "$work/containers.bicep" "$work/main.bicepparam" 2>&1)
status=$?
check "a key that only an anchor gives is compared like a literal one" test "$status" != 0
check "the anchored key is named when Azure lacks it" has "FAIL booking-svc: MongoDb__Host is in compose but not in Azure's booking-svc container"

out=$("$script" "$work/nothing.yml" "$work/containers.bicep" "$work/main.bicepparam" 2>&1)
status=$?
check "a missing file fails" test "$status" != 0

# The repo's own files, with the script's own list: develop passes.
# The loop names its containers from a map (#555): containerNames[service.context], so an entry can have a name that
# isn't <context>-svc, like the MCP server's mcp-server.
sed -e "s/^    name: '\${service.context}-svc'$/    name: containerNames[service.context]/" \
  -e "s/^  membership: \[\]$/  membership: []\n  mcp: [\n    {\n      name: 'Gateway__BaseUrl'\n    }\n  ]/" \
  "$work/containers.bicep" >"$work/named.bicep"
cat >>"$work/named.bicep" <<'BICEP'

var containerNames = {
  booking: 'booking-svc'
  membership: 'membership-svc'
  mcp: 'mcp-server'
}
BICEP
sed 's/^]$/  {\n    context: '"'mcp'"'\n    image: '"'albertarnason\/mcpserver'"'\n  }\n]/' "$work/main.bicepparam" >"$work/named.bicepparam"
membership_keys="Vault__Address Vault__Token"
compose Vault__Address Vault__Token
printf '  mcp-server:\n    environment:\n      Gateway__BaseUrl: x\n' >>"$work/services.yml"
out=$(COMPOSE_AZURE_LOCAL_ONLY="" "$script" "$work/services.yml" "$work/named.bicep" "$work/named.bicepparam" 2>&1)
status=$?
check "containers named by containerNames[service.context] pass" test "$status" = 0
check "an entry is compared under its name in containerNames" has "booking-svc (Azure: booking-svc)"
check "an entry whose name isn't <context>-svc is compared under that name" has "mcp-server (Azure: mcp-server)"

printf '      Only__InCompose: x\n' >>"$work/services.yml"
out=$(COMPOSE_AZURE_LOCAL_ONLY="" "$script" "$work/services.yml" "$work/named.bicep" "$work/named.bicepparam" 2>&1)
status=$?
check "a key that mcp-server's Azure container lacks fails, named" has "FAIL mcp-server: Only__InCompose is in compose but not in Azure's mcp-server container"

# A service's list can be built with concat(), so a setting can depend on a parameter (#762): membership's payment
# provider settings.
sed "s/^  membership: \[\]$/  membership: concat([], empty(url) ? [] : [\n    {\n      name: 'PaymentProvider__BaseUrl'\n    }\n  ])/" \
  "$work/containers.bicep" >"$work/concat.bicep"
membership_keys="Vault__Address Vault__Token PaymentProvider__BaseUrl"
compose Vault__Address Vault__Token
out=$(COMPOSE_AZURE_LOCAL_ONLY="" "$script" "$work/services.yml" "$work/concat.bicep" "$work/main.bicepparam" 2>&1)
status=$?
check "a setting in a list built with concat() is in the service's container" test "$status" = 0

out=$("$script" 2>&1)
status=$?
check "the repo's compose and Azure files pass with the local-only list in the script" test "$status" = 0
check "the monthly charge is not local only: Azure's Membership gets it (#762)" lacks "local only: membership-svc MonthlyCharge__Enabled"
check "the payment provider address is not local only (#762)" lacks "local only: membership-svc PaymentProvider__BaseUrl"

exit "$failures"
