#!/usr/bin/env bash
# Acceptance check for #1151: Grafana's alerts reach the receiver the group chose (e-mail), the contact
# point and the notification policy are provisioned as code, and in CI one test alert reaches the compose
# mock-server through the notification policy.
#
# Run it from anywhere in the repo:  deploy/compose/alert-receiver.test.sh
# deploy-check runs it (tools/ci/deploy-check.sh runs every deploy/**/*.test.sh). Needs python3 with
# PyYAML, Docker with Compose v2, jq and curl. It starts grafana, loki and mock-server in a compose
# project of its own (fitlife-alert-test) and removes them again, so it never touches your stack:
# run it with your own stack stopped, like the other acceptance checks.
# Usage: exit code 0 = every check passes.
set -uo pipefail

here=$(cd "$(dirname "$0")" && pwd)
alerting=$here/grafana/provisioning/alerting
env_file=$here/.env.example
project=fitlife-alert-test
work=$(mktemp -d "${TMPDIR:-/tmp}/alert-receiver-test.XXXXXX")
failures=0

fail() {
  failures=$((failures + 1))
  printf 'FAIL: %s\n' "$*" >&2
}
ok() { printf 'ok: %s\n' "$*"; }

cleanup() { compose down -v --remove-orphans >/dev/null 2>&1 || true; }
trap 'cleanup; rm -rf "$work"' EXIT

# The same isolation as tools/ci/deploy-check.sh: only .env.example, nothing from your shell or .env.
compose() {
  local keep=(PATH="$PATH" HOME="$HOME")
  local var
  for var in DOCKER_HOST DOCKER_CONTEXT DOCKER_CONFIG DOCKER_CERT_PATH DOCKER_TLS_VERIFY; do
    if [[ -n ${!var:-} ]]; then keep+=("$var=${!var}"); fi
  done
  env -i "${keep[@]}" docker compose --project-directory "$here" -p "$project" \
    --env-file "$env_file" -f "$here/compose.yaml" --profile full "$@"
}

env_value() { sed -n "s/^$1=//p" "$env_file"; }

# ---------------------------------------------------------------------------------------------------
# 1. The provisioning as code: an e-mail contact point with the address from an environment variable,
#    the group's notification policy, and the text the issue names.
echo "== the provisioning as code"
if ! python3 - "$alerting" "$here" <<'PY'
import os
import re
import sys

import yaml

alerting, compose_dir = sys.argv[1], sys.argv[2]
failed = 0


def check(ok, what):
    global failed
    print(("ok: " if ok else "FAIL: ") + what)
    if not ok:
        failed += 1


def read(path):
    try:
        with open(path, encoding="utf-8") as file:
            return file.read()
    except FileNotFoundError:
        return None


def document(name):
    content = read(os.path.join(alerting, name))
    if content is None:
        check(False, f"alerting/{name} exists")
        return None, None
    try:
        return yaml.safe_load(content), content
    except yaml.YAMLError as error:
        check(False, f"alerting/{name} is valid YAML: {error}")
        return None, content


points, points_text = document("contact-points.yml")
if points_text is not None:
    check(True, "alerting/contact-points.yml exists")
    check(re.search(r"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+", points_text) is None,
          "no e-mail address is committed in alerting/contact-points.yml")
    entries = points.get("contactPoints") or [] if isinstance(points, dict) else []
    group = next((point for point in entries if point.get("name") == "group-email"), None)
    check(group is not None, "the group-email contact point is provisioned")
    email = next((r for r in (group or {}).get("receivers", []) if r.get("type") == "email"), None)
    check(email is not None
          and email.get("settings", {}).get("addresses") == "$__env{ALERT_EMAIL_ADDRESSES}",
          "group-email is an e-mail receiver whose address comes from $__env{ALERT_EMAIL_ADDRESSES}")
    mock = next((point for point in entries if point.get("name") == "alert-mock"), None)
    webhook = next((r for r in (mock or {}).get("receivers", []) if r.get("type") == "webhook"), None)
    check(webhook is not None
          and webhook.get("settings", {}).get("url") == "http://mock-server:8080/alert-webhook",
          "the alert-mock receiver posts the acceptance check's test alert to the compose mock-server")

policies, policies_text = document("notification-policies.yml")
if policies_text is not None:
    check(True, "alerting/notification-policies.yml exists")
    roots = (policies or {}).get("policies") or [] if isinstance(policies, dict) else []
    root = roots[0] if roots else {}
    check(root.get("receiver") == "group-email", "the notification policy sends every alert to group-email")
    check(root.get("group_interval") == "4h" and root.get("repeat_interval") == "4h",
          "one message per alert group per 4 hours (group_interval and repeat_interval are 4h)")
    check(bool(root.get("group_by")), "the policy groups its messages by at least one label")
    route = next((r for r in root.get("routes", []) if r.get("receiver") == "alert-mock"), None)
    matchers = (route or {}).get("object_matchers") or []
    check(["severity", "=", "test"] in matchers,
          "the test route sends only an alert labelled severity=test to alert-mock")

monitoring = read(os.path.join(compose_dir, "monitoring.yml")) or ""
check(re.search(r"^      ALERT_EMAIL_ADDRESSES: \$\{ALERT_EMAIL_ADDRESSES:-[^}]*\.invalid\}", monitoring,
                re.MULTILINE) is not None,
      "monitoring.yml gives Grafana ALERT_EMAIL_ADDRESSES, with a reserved .invalid address while it is unset")

env_example = read(os.path.join(compose_dir, ".env.example")) or ""
check(re.search(r"^ALERT_EMAIL_ADDRESSES=[ \t]*$", env_example, re.MULTILINE) is not None,
      ".env.example has an empty ALERT_EMAIL_ADDRESSES: the address stays in each member's own .env")

readme = read(os.path.join(compose_dir, "README.md")) or ""
check("ALERT_EMAIL_ADDRESSES" in readme, "README.md says where the alert address goes")
check("show only in Grafana" in readme,
      "README.md says that without the address the alerts show only in Grafana")
for name, content in [("README.md", readme),
                      ("alerting/error-rate.yml", read(os.path.join(alerting, "error-rate.yml")) or ""),
                      ("alerting/server-errors.yml", read(os.path.join(alerting, "server-errors.yml")) or "")]:
    check("picks a channel" not in content, f"{name} no longer says the channel is undecided")

sys.exit(1 if failed else 0)
PY
then
  fail "the provisioning checks failed"
fi

if ((failures > 0)); then
  printf '\n%d provisioning check(s) failed; the delivery check is not run\n' "$failures" >&2
  exit 1
fi

# ---------------------------------------------------------------------------------------------------
# 2. One test alert through the provisioned notification policy reaches the compose mock-server.
echo
echo "== one test alert through the policy to the mock-server"
CREDS_USER=$(env_value GRAFANA_ADMIN_USER)
CREDS_PASSWORD=$(env_value GRAFANA_ADMIN_PASSWORD)
BASE=http://grafana:3000/grafana
grafana() { compose exec -T mock-server curl -sS -u "$CREDS_USER:$CREDS_PASSWORD" \
  -H 'Content-Type: application/json' "$@"; }
mock_admin() { compose exec -T mock-server curl -fsS "$@"; }

if [[ -z $CREDS_USER || -z $CREDS_PASSWORD ]]; then
  fail ".env.example has no GRAFANA_ADMIN_USER or GRAFANA_ADMIN_PASSWORD"
  printf '\n%d check(s) failed\n' "$failures" >&2
  exit 1
fi

if compose up -d --wait grafana mock-server >"$work/up.log" 2>&1; then
  ok "grafana, loki and mock-server are healthy"
else
  fail "the stack did not become healthy"
  compose logs grafana loki mock-server >&2 || true
  printf '\n%d check(s) failed\n' "$failures" >&2
  exit 1
fi

# The provisioned contact points: $__env{ALERT_EMAIL_ADDRESSES} is expanded to the compose default, and
# the webhook points at the mock-server.
points=$(grafana "$BASE/api/v1/provisioning/contact-points" 2>/dev/null || true)
address=$(jq -r '[.[]? | select(.name == "group-email" and .type == "email") | .settings.addresses] | first // empty' \
  <<<"${points:-[]}" 2>/dev/null || true)
if [[ $address == "alerts-not-configured@fitlife.invalid" ]]; then
  ok "grafana provisioned group-email with the address from ALERT_EMAIL_ADDRESSES"
else
  fail "grafana's group-email address is '${address}', expected the .invalid stand-in from monitoring.yml"
fi
url=$(jq -r '[.[]? | select(.name == "alert-mock" and .type == "webhook") | .settings.url] | first // empty' \
  <<<"${points:-[]}" 2>/dev/null || true)
if [[ $url == "http://mock-server:8080/alert-webhook" ]]; then
  ok "grafana provisioned alert-mock, a webhook to the compose mock-server"
else
  fail "grafana's alert-mock webhook url is '${url}'"
fi

policy=$(grafana "$BASE/api/v1/provisioning/policies" 2>/dev/null || true)
if [[ $(jq -r '.receiver // empty' <<<"${policy:-{}}" 2>/dev/null) == group-email &&
  $(jq -r '.repeat_interval // empty' <<<"${policy:-{}}" 2>/dev/null) == 4h ]]; then
  ok "grafana provisioned the policy: group-email, one message per alert group per 4 hours"
else
  fail "grafana's provisioned policy is not group-email with a 4h repeat interval"
fi

# An always-firing rule, created through the API, carries severity=test, so the policy routes its one
# test alert to alert-mock. The rule is not part of the stack: the stack does not alert on itself.
folder_uid=""
for _ in $(seq 1 20); do
  folders=$(grafana "$BASE/api/folders" 2>/dev/null || true)
  folder_uid=$(jq -r '.[]? | select(.title == "FitLife") | .uid' <<<"${folders:-[]}" 2>/dev/null | head -1)
  [[ -n $folder_uid ]] && break
  sleep 2
done

if [[ -z $folder_uid ]]; then
  fail "grafana has no FitLife folder to create the test rule in"
else
  mock_admin -X DELETE http://localhost:8080/__admin/requests >/dev/null 2>&1 || true
  rule=$(cat <<JSON
{"title":"alert delivery test","ruleGroup":"alert-delivery-test","folderUID":"$folder_uid",
 "condition":"B","data":[
  {"refId":"A","datasourceUid":"__expr__","relativeTimeRange":{"from":0,"to":0},
   "model":{"refId":"A","type":"math","expression":"1"}},
  {"refId":"B","datasourceUid":"__expr__","relativeTimeRange":{"from":0,"to":0},
   "model":{"refId":"B","type":"threshold","expression":"A",
            "conditions":[{"evaluator":{"type":"gt","params":[0]}}]}}],
 "noDataState":"OK","execErrState":"OK","for":"0s","labels":{"severity":"test"},
 "annotations":{"summary":"alert delivery test"},"orgID":1}
JSON
)
  created=$(grafana -d "$rule" "$BASE/api/v1/provisioning/alert-rules" 2>/dev/null || true)
  rule_uid=$(jq -r '.uid // empty' <<<"${created:-{}}" 2>/dev/null || true)
  if [[ -n $rule_uid ]]; then
    ok "the always-firing test rule (severity=test) is created"
  else
    fail "grafana did not create the test rule: ${created:-no response}"
  fi

  delivered=0
  for _ in $(seq 1 60); do
    sleep 3
    journal=$(mock_admin http://localhost:8080/__admin/requests 2>/dev/null || true)
    hits=$(jq -r '[.requests[]?
      | select(.request.method == "POST" and .request.url == "/alert-webhook"
               and (.request.body // "" | test("alert delivery test"))
               and (.request.body // "" | test("alert-mock")))] | length' \
      <<<"${journal:-{}}" 2>/dev/null || true)
    if [[ ${hits:-0} -ge 1 ]]; then
      delivered=1
      break
    fi
  done
  if [[ $delivered -eq 1 ]]; then
    ok "one test alert reached the compose mock-server through the notification policy"
  else
    fail "no test alert reached the mock-server's /alert-webhook within 3 minutes"
    printf '%s\n' "${journal:-no journal}" | head -c 2000 >&2
  fi
fi

if ((failures > 0)); then
  printf '\n%d check(s) failed\n' "$failures" >&2
  exit 1
fi
printf '\nall alert receiver checks pass\n'
