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
#   2. the gateway gets a certificate from Pebble over TLS-ALPN-01, and answers /health on 443 with it, for its name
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
if compose run --rm --no-deps --entrypoint sh -v /dev/null:/etc/nginx/templates/acme.conf.template:ro \
  -v /dev/null:/etc/nginx/templates/tls.listen.template:ro gateway -c \
  'rm -f /docker-entrypoint.d/05-trust-pebble.sh 2>/dev/null; /docker-entrypoint.sh nginx -t && ! grep -rq "acme\|listen 443" /etc/nginx/conf.d/' >/dev/null 2>&1; then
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
if compose logs pebble 2>&1 | grep -q 'tls-alpn-01'; then
  ok "Pebble validated the name over tls-alpn-01"
else
  fail "Pebble's log names no tls-alpn-01 validation"
fi

# 3. A restart reuses the stored certificate: no new order.
if [[ -n $served ]]; then
  orders_before=$(compose logs pebble 2>&1 | grep -c 'POST /order-finalize' || true)
  compose restart gateway >/dev/null 2>&1
  again=""
  for _ in $(seq 1 15); do
    if compose exec -T gateway sh -c "$fetch_root && $health" >/dev/null 2>&1; then
      again=yes
      break
    fi
    sleep 2
  done
  orders_after=$(compose logs pebble 2>&1 | grep -c 'POST /order-finalize' || true)
  if [[ -n $again && $(serial) == "$first" && $orders_after == "$orders_before" ]]; then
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
