#!/usr/bin/env bash
# Acceptance check for #1097 (ADR 012): the compose stack sends Identity's e-mail (the Nulstillingslink) to Mailpit, a
# local mail catcher, so it runs without the real mail provider, and you read the mail in Mailpit's web page.
#
# Run it from anywhere in the repo:  deploy/compose/mail-catcher.test.sh
# Needs Docker with Compose v2 and jq. It only renders the configuration (docker compose config); it starts nothing.
#
# Checks:
#   1. infrastructure.yml has a mailpit service on a axllent/mailpit:vX.Y.Z@sha256:<digest> image (pinned by digest, ADR 004), the one the integration test
#      uses (tests/IdentityService.IntegrationTests/Mail/SmtpPasswordResetMailSenderTests.cs), in no profile, so the
#      light stack can mail a link too
#   2. mailpit publishes its web page on 127.0.0.1:${MAILPIT_HOST_PORT:-8025}, has a healthcheck, and publishes no
#      SMTP port: only the services send mail, over the compose network
#   3. identity-svc sends to mailpit:1025 without TLS or a log-in (Smtp__Host, Smtp__Port, Smtp__Security None, no
#      Smtp__Username), from an address (Smtp__From)
#   4. the link in the mail points at the stack's own gateway (PasswordReset__LinkPage on GATEWAY_PORT)
#   5. ports.sh shifts MAILPIT_HOST_PORT, .env.example sets it, and README.md names Mailpit and its port
set -euo pipefail

ROOT=$(git rev-parse --show-toplevel)
COMPOSE_DIR=$ROOT/deploy/compose
ENV_FILE=$COMPOSE_DIR/.env.example
README=$COMPOSE_DIR/README.md
MAIL_TEST=$ROOT/tests/IdentityService.IntegrationTests/Mail/SmtpPasswordResetMailSenderTests.cs

failures=0
fail() {
  failures=$((failures + 1))
  printf 'FAIL: %s\n' "$*" >&2
}
ok() { printf 'ok: %s\n' "$*"; }

# config: `docker compose config`'s JSON with only .env.example (nothing from your shell or .env), all profiles off
config() {
  local keep=(PATH="$PATH" HOME="$HOME")
  local var
  for var in DOCKER_HOST DOCKER_CONTEXT DOCKER_CONFIG DOCKER_CERT_PATH DOCKER_TLS_VERIFY; do
    if [[ -n ${!var:-} ]]; then keep+=("$var=${!var}"); fi
  done
  env -i "${keep[@]}" COMPOSE_PROFILES= docker compose --project-directory "$COMPOSE_DIR" --env-file "$ENV_FILE" \
    -f "$COMPOSE_DIR/compose.yaml" config --format json
}

json=$(config)
mailpit=$(jq -c '.services.mailpit // empty' <<<"$json")
identity_env=$(jq -c '.services["identity-svc"].environment // {}' <<<"$json")
env_value() { jq -r --arg key "$1" '.[$key] // ""' <<<"$identity_env"; }

# 1. The service and its image.
if [[ -z $mailpit ]]; then
  fail "the light stack (no profile) has no mailpit service"
else
  image=$(jq -r '.image // ""' <<<"$mailpit")
  test_image=$(grep -oE 'axllent/mailpit:v[0-9]+\.[0-9]+\.[0-9]+@sha256:[0-9a-f]{64}' "$MAIL_TEST" | head -1 || true)
  if [[ $image =~ ^axllent/mailpit:v[0-9]+\.[0-9]+\.[0-9]+@sha256:[0-9a-f]{64}$ && $image == "$test_image" ]]; then
    ok "mailpit runs $image, the integration test's image, in no profile"
  else
    fail "mailpit's image is '${image:-<none>}', wanted axllent/mailpit:vX.Y.Z@sha256:<digest> equal to the test's '${test_image:-<none>}'"
  fi

  # 2. Its ports and healthcheck.
  ports=$(jq -r '(.ports // [])[] | "\(.host_ip // "")/\(.published)->\(.target)"' <<<"$mailpit")
  if [[ $ports == "127.0.0.1/8025->8025" ]]; then
    ok "mailpit publishes only its web page, on 127.0.0.1:8025"
  else
    fail "mailpit publishes '${ports:-<nothing>}', wanted only 127.0.0.1/8025->8025"
  fi
  if [[ -n $(jq -r '.healthcheck.test // empty | tostring' <<<"$mailpit") ]]; then
    ok "mailpit has a healthcheck"
  else
    fail "mailpit has no healthcheck"
  fi
fi

# 3. Identity sends to it.
if [[ $(env_value Smtp__Host) == mailpit && $(env_value Smtp__Port) == 1025 && $(env_value Smtp__Security) == None &&
  -z $(env_value Smtp__Username) && -n $(env_value Smtp__From) ]]; then
  ok "identity-svc sends from $(env_value Smtp__From) to mailpit:1025, without TLS or a log-in"
else
  fail "identity-svc's Smtp__Host/Port/Security/Username/From are '$(env_value Smtp__Host)' '$(env_value Smtp__Port)' '$(env_value Smtp__Security)' '$(env_value Smtp__Username)' '$(env_value Smtp__From)', wanted mailpit 1025 None, no username and an address"
fi

# 4. The link points at the stack's gateway.
gateway_port=$(jq -r '.services.gateway.ports[0].published // ""' <<<"$json")
link_page=$(env_value PasswordReset__LinkPage)
if [[ -n $gateway_port && $link_page == "http://localhost:$gateway_port/"* ]]; then
  ok "the link page is $link_page, on the gateway's port"
else
  fail "PasswordReset__LinkPage is '${link_page:-<none>}', wanted http://localhost:${gateway_port:-<gateway port>}/..."
fi

# 5. The port shifts with the others, and is documented.
if grep -q 'MAILPIT_HOST_PORT=.*PORT_OFFSET' "$COMPOSE_DIR/ports.sh" && grep -qx 'MAILPIT_HOST_PORT=8025' "$ENV_FILE"; then
  ok "ports.sh shifts MAILPIT_HOST_PORT and .env.example sets it to 8025"
else
  fail "ports.sh doesn't shift MAILPIT_HOST_PORT, or .env.example doesn't set MAILPIT_HOST_PORT=8025"
fi
if grep -q 'Mailpit' "$README" && grep -q 'MAILPIT_HOST_PORT' "$README"; then
  ok "README.md names Mailpit and MAILPIT_HOST_PORT"
else
  fail "README.md doesn't name Mailpit and MAILPIT_HOST_PORT"
fi

if [[ $failures -gt 0 ]]; then
  printf '%d check(s) failed\n' "$failures" >&2
  exit 1
fi
echo "all mail-catcher checks passed"
