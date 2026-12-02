#!/usr/bin/env bash
# Acceptance check for #1149: every API service has a Grafana alert rule on its share of 5xx answers, read from the
# RequestFinished lines of #976. Over 5 % for 5 minutes fires; fewer than 20 requests in the window never does.
# deploy-check runs it (tools/ci/deploy-check.sh runs every deploy/**/*.test.sh). Needs python3 with PyYAML.
# Usage: deploy/compose/server-error-alerts.test.sh   (exit code 0 = every check passes)
set -uo pipefail

here=$(cd "$(dirname "$0")" && pwd)
rules="$here/grafana/provisioning/alerting/server-errors.yml"

python3 - "$rules" booking-svc identity-svc membership-svc notification-svc <<'PY'
import sys
import yaml

path, services = sys.argv[1], sys.argv[2:]
failed = 0


def check(ok, what):
    global failed
    print(("ok: " if ok else "FAIL: ") + what)
    if not ok:
        failed += 1


try:
    with open(path, encoding="utf-8") as file:
        document = yaml.safe_load(file)
except FileNotFoundError:
    print(f"FAIL: {path} doesn't exist")
    sys.exit(1)

rules = {rule["uid"]: rule for group in document.get("groups", []) for rule in group.get("rules", [])}
for service in services:
    rule = rules.get(f"{service}-5xx-share")
    check(rule is not None, f"{service} has the rule {service}-5xx-share")
    if rule is None:
        continue
    queries = {item["refId"]: item for item in rule["data"]}
    exprs = [item["model"].get("expr", "") for item in rule["data"]]
    check(any(f'app="{service}"' in expr and "RequestFinished" in expr and "StatusCode>=500" in expr and "[5m]" in expr for expr in exprs),
          f"{service}: one query counts its RequestFinished lines with StatusCode>=500 over 5 minutes")
    check(any(f'app="{service}"' in expr and "RequestFinished" in expr and "StatusCode>=500" not in expr and "[5m]" in expr for expr in exprs),
          f"{service}: one query counts all its RequestFinished lines over 5 minutes")
    condition = queries.get(rule["condition"], {}).get("model", {})
    expression = condition.get("expression", "").replace(" ", "")
    check(condition.get("type") == "math" and "0.05" in expression and ">=20" in expression,
          f"{service}: the condition fires over 5 % (0.05) and only with at least 20 requests")
    check(rule.get("for") == "5m", f"{service}: it fires after 5 minutes over the line")
    check(rule.get("noDataState") == "OK", f"{service}: no requests is no alert")
    check(rule.get("labels", {}).get("app") == service, f"{service}: the alert carries app={service}")

if failed:
    print(f"{failed} check(s) failed")
    sys.exit(1)
print("all server-error alert checks pass")
PY
