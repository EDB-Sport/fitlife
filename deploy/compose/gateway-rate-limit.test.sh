#!/usr/bin/env bash
# Acceptance check for #366, #1195, #1261 and #1097: the gateway limits log-ins (POST /api/identity/tokens) per client
# address, and, with the same zone, password changes (PUT /api/identity/accounts/me/password, #1195), so they can't guess
# the current password, and password resets (POST /api/identity/password-reset and /password-reset/confirm, #1097), so
# they can't send mails or guess tokens without limit. Each with or without a trailing slash, in any letter case (#1261).
#
# Run it from anywhere in the repo:  deploy/compose/gateway-rate-limit.test.sh
# It only reads files. `nginx -t` on the rendered template is deploy-check's step 3 (tools/ci/deploy-check.sh),
# which renders it with the gateway's pinned image and environment.
#
# Checks:
#   1. the template has a limit_req_zone keyed on $binary_remote_addr, with ${LOGIN_RATE_LIMIT} as its rate
#   2. the location that each spelling of /api/identity/tokens, /api/identity/accounts/me/password,
#      /api/identity/password-reset and /api/identity/password-reset/confirm ends up in
#      (#1261: Identity's routing accepts a trailing slash and any letter case) has limit_req (burst ${LOGIN_RATE_BURST}), is routed as /api/identity/ is, and limit_req_status is 429.
#      No proxy_set_header in it: that would drop the server-level ones
#   3. Nginx takes the client address from X-Forwarded-For only from 127.0.0.1 (the callers inside
#      the Azure group, such as the member portal and the MCP server)
#   4. LOGIN_RATE_LIMIT and LOGIN_RATE_BURST are set for the gateway in services.yml, .env.example and containers.bicep
#   5. deploy/compose/README.md and deploy/azure/README.md say what is limited (all four paths) and that it answers 429
set -euo pipefail

ROOT=$(git rev-parse --show-toplevel)
TEMPLATE=$ROOT/deploy/compose/nginx/default.conf.template
SERVICES=$ROOT/deploy/compose/services.yml
ENV_FILE=$ROOT/deploy/compose/.env.example
BICEP=$ROOT/deploy/azure/modules/containers.bicep

failures=0
fail() {
  failures=$((failures + 1))
  printf 'FAIL: %s\n' "$*" >&2
}
ok() { printf 'ok: %s\n' "$*"; }

# has <description> <file> <extended regex>
has() {
  if grep -qE -- "$3" "$2"; then ok "$1"; else fail "$1 (no match for '$3' in ${2#"$ROOT"/})"; fi
}

# The template without comments, so a commented-out line doesn't count.
config=$(sed -e 's/#.*$//' "$TEMPLATE")

# The location nginx picks for a path, as "<modifier> <pattern>": an exact `location =` first, then the
# first regex location (`~` or `~*`) that matches, then the longest prefix. (No `^~` in the template.)
# Regexes are tried with grep -E, which is enough for the template's patterns.
location_for() {
  local path=$1 mod pattern best='' best_len=-1 flags
  while read -r mod pattern; do
    [[ $mod == '=' && $pattern == "$path" ]] && { printf '= %s\n' "$pattern"; return; }
  done <<<"$locations"
  while read -r mod pattern; do
    [[ $mod == '~' || $mod == '~*' ]] || continue
    flags=-qE
    [[ $mod == '~*' ]] && flags=-qiE
    if grep "$flags" -- "$pattern" <<<"$path"; then printf '%s %s\n' "$mod" "$pattern"; return; fi
  done <<<"$locations"
  while read -r mod pattern; do
    [[ $mod == prefix && $path == "$pattern"* && ${#pattern} -gt $best_len ]] && { best="prefix $pattern"; best_len=${#pattern}; }
  done <<<"$locations"
  printf '%s\n' "$best"
}

# Each location as "<modifier> <pattern>" (modifier "prefix" for none), one per line.
locations=$(sed -nE \
  -e 's/^[[:space:]]*location[[:space:]]+(=|~\*|~)[[:space:]]+([^[:space:]{]+)[[:space:]]*\{.*/\1 \2/p' \
  -e 's/^[[:space:]]*location[[:space:]]+([^=~[:space:]{][^[:space:]{]*)[[:space:]]*\{.*/prefix \1/p' <<<"$config")

# The body of the location given as "<modifier> <pattern>", up to its closing brace.
location_body() {
  local mod=${1%% *} pattern=${1#* }
  [[ $mod == prefix ]] && mod=''
  awk -v head="location $mod${mod:+ }$pattern" '
    !inside { line = $0; sub(/^[[:space:]]+/, "", line); gsub(/[[:space:]]+/, " ", line); sub(/ ?\{.*$/, "", line) }
    !inside && line == head { inside = 1; next }
    inside && /^[[:space:]]*\}/ { exit }
    inside { print }
  ' <<<"$config"
}

# 1. The zone.
if grep -qE 'limit_req_zone[[:space:]]+\$binary_remote_addr[[:space:]]+zone=login:[0-9]+m[[:space:]]+rate=\$\{LOGIN_RATE_LIMIT\};' <<<"$config"; then
  ok 'limit_req_zone keyed on $binary_remote_addr with rate=${LOGIN_RATE_LIMIT}'
else
  fail 'the template has no "limit_req_zone $binary_remote_addr zone=login:<n>m rate=${LOGIN_RATE_LIMIT};"'
fi

# 2. The location of every spelling of the log-in path (#366), the password change path (#1195) and the password
#    reset paths (#1097).
for path in /api/identity/tokens /api/identity/tokens/ /api/identity/Tokens /api/identity/TOKENS/ \
  /api/identity/accounts/me/password /api/identity/accounts/me/password/ \
  /api/identity/Accounts/Me/Password /api/identity/ACCOUNTS/ME/PASSWORD/ \
  /api/identity/password-reset /api/identity/password-reset/ /api/identity/Password-Reset /api/identity/PASSWORD-RESET/ \
  /api/identity/password-reset/confirm /api/identity/password-reset/confirm/ \
  /api/identity/Password-Reset/Confirm /api/identity/PASSWORD-RESET/CONFIRM/; do
  picked=$(location_for "$path")
  body=$(location_body "$picked")
  if [[ -z $body ]]; then
    fail "$path: no location found for it"
    continue
  fi
  if grep -qE 'limit_req[[:space:]]+zone=login[[:space:]]+burst=\$\{LOGIN_RATE_BURST\}' <<<"$body"; then
    ok "$path is limited: 'location $picked' has limit_req zone=login burst=\${LOGIN_RATE_BURST}"
  else
    fail "$path is not limited: 'location $picked' has no \"limit_req zone=login burst=\${LOGIN_RATE_BURST}\""
  fi
  if grep -qE 'proxy_pass[[:space:]]+\$identity_upstream;' <<<"$body" \
    && grep -qE 'set[[:space:]]+\$identity_upstream[[:space:]]+\$\{IDENTITY_URL\};' <<<"$body" \
    && grep -qE 'rewrite[[:space:]]+\^/api/identity/\(\.\*\)\$[[:space:]]+/\$1[[:space:]]+break;' <<<"$body"; then
    ok "$path is routed to Identity as /api/identity/ is"
  else
    fail "$path isn't routed to Identity as /api/identity/ is (set \$identity_upstream, rewrite, proxy_pass)"
  fi
  if grep -qE 'proxy_set_header' <<<"$body"; then
    fail "'location $picked' has a proxy_set_header, which drops the server-level ones there"
  fi
done
if grep -qE 'limit_req_status[[:space:]]+429;' <<<"$config"; then
  ok "limit_req_status 429"
else
  fail "the template has no 'limit_req_status 429;'"
fi

# 3. The client address from X-Forwarded-For, trusted only from 127.0.0.1 (the callers inside the group).
if grep -qE 'set_real_ip_from[[:space:]]+127\.0\.0\.1;' <<<"$config" && grep -qE 'real_ip_header[[:space:]]+X-Forwarded-For;' <<<"$config"; then
  ok "X-Forwarded-For is the client address, only from 127.0.0.1"
else
  fail "the template needs 'set_real_ip_from 127.0.0.1;' and 'real_ip_header X-Forwarded-For;'"
fi
trusted=$({ grep -oE 'set_real_ip_from[[:space:]]+[^;]+;' <<<"$config" || true; } | sed -E 's/set_real_ip_from[[:space:]]+//; s/;$//' | sort -u | tr '\n' ' ')
if [[ -n $trusted && $trusted != "127.0.0.1 " ]]; then
  fail "set_real_ip_from trusts more than 127.0.0.1: $trusted"
fi

# 4. The values.
for var in LOGIN_RATE_LIMIT LOGIN_RATE_BURST; do
  has "services.yml sets $var for the gateway" "$SERVICES" "^[[:space:]]+$var: "
  has ".env.example has $var" "$ENV_FILE" "^$var=[^[:space:]]+"
  has "containers.bicep sets $var for nginx" "$BICEP" "name: '$var'"
done

# 5. The READMEs.
for readme in deploy/compose/README.md deploy/azure/README.md; do
  has "$readme says log-in is limited and answers 429" "$ROOT/$readme" '/api/identity/tokens.*429|429.*/api/identity/tokens'
  has "$readme says the password change is limited too" "$ROOT/$readme" '/api/identity/tokens.*/api/identity/accounts/me/password'
  has "$readme says the password reset is limited too" "$ROOT/$readme" '/api/identity/tokens.*/api/identity/password-reset`.*/api/identity/password-reset/confirm'
done

if ((failures > 0)); then
  printf '\n%d check(s) failed.\n' "$failures" >&2
  exit 1
fi
printf '\nAll checks passed.\n'
