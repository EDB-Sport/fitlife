#!/usr/bin/env bash
# Acceptance check for #1392 (ADR 013): Nginx terminates TLS in Azure with its ACME module over TLS-ALPN-01 on 443,
# proven against Pebble, Let's Encrypt's test server, in the compose project deploy/azure/acme-check/compose.yaml.
#
# Run it from anywhere in the repo:  deploy/azure/acme-tls.test.sh
# Needs Docker with Compose v2. It starts the project fitlife-acme-check (never your own stack) and removes it again.
#
# Checks:
#   1. nginx -t passes on the Azure template set (the gateway template plus deploy/azure/nginx/*.template) with the
#      module loaded by the container's -g load_module, and on the compose template alone without the module
#   2. the gateway gets a certificate from Pebble over TLS-ALPN-01, and answers /health on 443 with it, for its name,
#      while :80 still answers plain HTTP/1.1 for the callers inside the group
#   3. after a restart the gateway serves the same certificate from its state_path and orders no new one (#650)
set -euo pipefail

ROOT=$(git rev-parse --show-toplevel)
CHECK_DIR=$ROOT/deploy/azure/acme-check
PROJECT=fitlife-acme-check
SITE=gateway.fitlife.test
DOCKER=${DOCKER:-docker}

failures=0
fail() {
  failures=$((failures + 1))
  printf 'FAIL: %s\n' "$*" >&2
}
ok() { printf 'ok: %s\n' "$*"; }

compose() { "$DOCKER" compose -p "$PROJECT" --project-directory "$CHECK_DIR" -f "$CHECK_DIR/compose.yaml" "$@"; }
cleanup() { compose down -v --remove-orphans >/dev/null 2>&1 || true; }
trap cleanup EXIT
cleanup

for file in "$ROOT/deploy/azure/nginx/acme.conf.template" "$ROOT/deploy/azure/nginx/tls.listen.template"; do
  if [[ ! -f $file ]]; then
    fail "${file#"$ROOT"/} does not exist"
  fi
done
if ((failures > 0)); then
  printf '\n%d check(s) failed\n' "$failures" >&2
  exit 1
fi

# 1. nginx -t on both template sets. --no-deps: Pebble isn't needed to parse the config.
if compose run --rm --no-deps --entrypoint sh gateway -c \
  '/docker-entrypoint.sh nginx -t -g "load_module modules/ngx_http_acme_module.so;"' >/dev/null 2>&1; then
  ok "nginx -t passes on the Azure templates with the ACME module loaded"
else
  compose run --rm --no-deps --entrypoint sh gateway -c \
    '/docker-entrypoint.sh nginx -t -g "load_module modules/ngx_http_acme_module.so;"' >&2 || true
  fail "nginx -t fails on the Azure templates (see above)"
fi
# Compose mounts only the gateway template, so render that one alone (the entrypoint reads NGINX_ENVSUBST_TEMPLATE_DIR).
compose_only='mkdir /tmp/compose-templates && cp /etc/nginx/templates/default.conf.template /tmp/compose-templates/ &&
  NGINX_ENVSUBST_TEMPLATE_DIR=/tmp/compose-templates /docker-entrypoint.sh nginx -t &&
  ! grep -rqE "^[[:space:]]*(acme_|listen[[:space:]]+443)" /etc/nginx/conf.d/'
if compose run --rm --no-deps --entrypoint sh gateway -c "$compose_only" >/dev/null 2>&1; then
  ok "nginx -t passes on the compose template alone, without the module"
else
  fail "nginx -t fails on the compose template without the ACME module"
fi

# 2. The certificate over TLS-ALPN-01, served on 443.
compose up -d >/dev/null 2>&1 || fail "the check's compose project doesn't start"
# Pebble's issuing root, from its management API (the gateway trusts Pebble's CA after trust-pebble.sh).
fetch_root='curl -sf https://pebble:15000/roots/0 > /tmp/pebble-root.pem'
health="curl -sf --cacert /tmp/pebble-root.pem --resolve $SITE:443:127.0.0.1 https://$SITE/health"
served=""
for _ in $(seq 1 30); do
  if compose exec -T gateway sh -c "$fetch_root && $health" >/dev/null 2>&1; then
    served=yes
    break
  fi
  sleep 2
done
serial() {
  compose exec -T gateway sh -c "curl -sv --cacert /tmp/pebble-root.pem --resolve $SITE:443:127.0.0.1 https://$SITE/health -o /dev/null 2>&1" |
    grep -iE 'serial|start date' | tr -d '\r' | head -2
}
if [[ -n $served ]]; then
  ok "the gateway answers https://$SITE/health with a certificate Pebble issued"
  first=$(serial)
else
  compose logs gateway pebble 2>&1 | tail -40 >&2
  fail "the gateway got no certificate from Pebble over TLS-ALPN-01 within 60 s (logs above)"
fi
# Pebble's log doesn't name the challenge type. Its http-01 port (81, pebble-config.json) has no listener and the
# check has no DNS server for dns-01, so an authorization set VALID can only come from tls-alpn-01 on 443.
# The internal gateway on :80 (portal, MCP server, probes) still answers plain HTTP/1.1 next to the 443 listener.
if compose exec -T gateway sh -c 'curl -sf --http1.1 http://127.0.0.1/health' >/dev/null 2>&1; then
  ok "the gateway still answers http://127.0.0.1/health on 80 over HTTP/1.1"
else
  fail "the gateway no longer answers plain HTTP/1.1 on 80"
fi
if compose logs pebble 2>&1 | grep -q 'set VALID by completed challenge'; then
  ok "Pebble validated the name over tls-alpn-01 (http-01 and dns-01 can't succeed here)"
else
  fail "Pebble set no authorization VALID, so tls-alpn-01 on 443 failed"
fi

# 3. A restart reuses the stored certificate: no new order.
if [[ -n $served ]]; then
  orders_before=$(compose logs pebble 2>&1 | grep -c 'Issued certificate serial' || true)
  # A new container, as an Azure stop and start gives: only the state_path volume carries the certificate over.
  compose up -d --force-recreate --no-deps gateway >/dev/null 2>&1
  again=""
  for _ in $(seq 1 15); do
    if compose exec -T gateway sh -c "$fetch_root && $health" >/dev/null 2>&1; then
      again=yes
      break
    fi
    sleep 2
  done
  orders_after=$(compose logs pebble 2>&1 | grep -c 'Issued certificate serial' || true)
  if [[ -n $again && -n $first && $(serial) == "$first" && $orders_before -ge 1 && $orders_after == "$orders_before" ]]; then
    ok "after a restart the gateway serves the same certificate from its state_path, with no new order"
  else
    fail "after a restart: served=${again:-no}, same certificate=$([[ $(serial) == "$first" ]] && echo yes || echo no), orders $orders_before -> $orders_after"
  fi
fi

if ((failures > 0)); then
  printf '\n%d check(s) failed\n' "$failures" >&2
  exit 1
fi
echo "all checks passed"
