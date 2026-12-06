#!/usr/bin/env bash
# Acceptance check for #655: a cost budget with the owner's alert limits on each live subscription, checked offline.
# It compiles deploy/azure/budget.bicep to ARM JSON and reads deploy/azure/README.md. It needs no Azure login and
# creates nothing.
#
# Run it from anywhere in the repo:  deploy/azure/budget.test.sh
# Needs bash, git, python3 and the Bicep CLI (`az bicep install`, or BICEP=<path to bicep>).
#
# Checks:
#   1. the budget amount is a parameter with no default, so each subscription's run passes its own (its credit minus
#      a margin); the 30 DKK default is gone
#   2. the alerts are the owner's limits: actual 10 %, 25 %, 50 % and 90 %, and forecast 100 %, and no other
#   3. every alert goes to the contactEmails parameter, and no address is committed in budget.bicep
#   4. the README's one-time setup runs the budget once per Enabled subscription with --subscription and a given
#      amount, and says that a Disabled one answers ReadOnlyDisabledSubscription
set -euo pipefail

ROOT=$(git rev-parse --show-toplevel)
cd "$ROOT"

WORK=$(mktemp -d "${TMPDIR:-/tmp}/budget-test.XXXXXX")
trap 'rm -rf "$WORK"' EXIT

if [[ -n ${BICEP:-} ]]; then
  "$BICEP" build deploy/azure/budget.bicep --stdout >"$WORK/budget.json"
else
  az bicep build --file deploy/azure/budget.bicep --stdout >"$WORK/budget.json"
fi

python3 - "$WORK/budget.json" deploy/azure/budget.bicep deploy/azure/README.md <<'PY'
import json, re, sys

template = json.load(open(sys.argv[1]))
bicep = open(sys.argv[2]).read()
readme = open(sys.argv[3]).read()
failures = []

def check(name, ok):
    print(("ok   " if ok else "FAIL ") + name)
    if not ok:
        failures.append(name)

# 1. The amount has no default.
amount = template["parameters"].get("amount", {})
check("1. the budget amount is a parameter", bool(amount))
check("1. the budget amount has no default, so each run passes its subscription's own", "defaultValue" not in amount)

# 2. The owner's limits, and no other.
resources = template["resources"]
resources = resources.values() if isinstance(resources, dict) else resources  # symbolic names (languageVersion 2.0)
budgets = [r for r in resources if r.get("type") == "Microsoft.Consumption/budgets"]
check("2. there is one budget", len(budgets) == 1)
notifications = budgets[0]["properties"]["notifications"].values() if budgets else []
limits = sorted((n["thresholdType"], int(n["threshold"])) for n in notifications if n.get("enabled", True))
wanted = sorted([("Actual", 10), ("Actual", 25), ("Actual", 50), ("Actual", 90), ("Forecasted", 100)])
check(f"2. the alerts are actual 10/25/50/90 % and forecast 100 % (found {limits})", limits == wanted)
check("2. every alert fires when the cost goes over its limit",
      all(n.get("operator") == "GreaterThan" for n in notifications))

# 3. Every alert goes to the parameter; no address in the file.
check("3. every alert goes to contactEmails",
      all(n.get("contactEmails") == "[parameters('contactEmails')]" for n in notifications))
check("3. no e-mail address is committed in budget.bicep",
      not re.search(r"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[a-z]{2,}", bicep.replace("someone@example.com", "")))

# 4. The README runs it per Enabled subscription.
setup = readme.split("## One-time setup", 1)[-1].split("\n## ", 1)[0]
budget_lines = [line for line in setup.splitlines() if "budget.bicep" in line]
check("4. the one-time setup runs budget.bicep", bool(budget_lines))
text = "\n".join(budget_lines)
check("4. the run names the subscription (--subscription)", "--subscription" in text)
check("4. the run passes the amount", re.search(r"amount=", text) is not None)
check("4. the run is once per Enabled subscription", re.search(r"each\b.*\bEnabled", text) is not None)
check("4. a Disabled subscription answers ReadOnlyDisabledSubscription", "ReadOnlyDisabledSubscription" in text)

if failures:
    print(f"\n{len(failures)} check(s) failed")
    sys.exit(1)
print("\nall budget checks passed")
PY
