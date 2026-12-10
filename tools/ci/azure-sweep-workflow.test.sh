#!/usr/bin/env bash
# Checks azure-sweep.yml (issue #651): every 12 hours, and by hand, it stops the Azure container group if it is left
# running, unless a deploy finished less than 30 minutes ago. Since #918 it does so in every Enabled subscription of the
# repository variable AZURE_SUBSCRIPTION_IDS (the loop is tools/ci/azure-sweep.sh, tested by azure-sweep.test.sh). The workflow never runs on a PR, so this static check
# (with actionlint, tools/ci/static-check.sh, and tools/ci/azure-stop-plan.test.sh for the decision) is its proof.
# Usage: tools/ci/azure-sweep-workflow.test.sh   (from the repo root, or anywhere in the repo; exit 0 = all pass)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
test_report_needs_python3
set -uo pipefail

cd "$(git -C "$(dirname "$0")" rev-parse --show-toplevel)" || exit 2

[ -f .github/workflows/azure-sweep.yml ] || { echo "FAIL  .github/workflows/azure-sweep.yml is missing"; exit 1; }

python3 -I - .github/workflows/azure-sweep.yml .github/workflows/deploy.yml <<'PY'
import re
import sys
import yaml

sweep_path, deploy_path = sys.argv[1], sys.argv[2]
failures = []

def check(ok, message):
    print(("PASS  " if ok else "FAIL  ") + message)
    if not ok:
        failures.append(message)

def load(path):
    with open(path, encoding="utf-8") as f:
        workflow = yaml.safe_load(f)
    # PyYAML reads the key `on` as the boolean True
    return workflow, workflow.get("on", workflow.get(True)) or {}

def step_named(steps, prefix):
    for step in steps:
        if str(step.get("name", "")).startswith(prefix):
            return step
    return {}

sweep, sweep_on = load(sweep_path)
with open(sweep_path, encoding="utf-8") as f:
    sweep_text = f.read()
deploy, _ = load(deploy_path)

check(set(sweep_on) == {"schedule", "workflow_dispatch"},
      "azure-sweep.yml runs on a schedule and by hand, never on a push or a PR")
crons = [entry.get("cron", "") for entry in sweep_on.get("schedule") or []]
hours = crons[0].split()[1] if len(crons) == 1 and len(crons[0].split()) == 5 else ""
check(re.fullmatch(r"(\d{1,2},\d{1,2}|\*/12)", hours) is not None
      and (hours == "*/12" or abs(int(hours.split(",")[0]) - int(hours.split(",")[1])) == 12),
      "one schedule, every 12 hours")

jobs = sweep.get("jobs") or {}
check(len(jobs) == 1, "azure-sweep.yml has one job")
job = next(iter(jobs.values()), {})
environment = job.get("environment")
environment_name = environment.get("name") if isinstance(environment, dict) else environment
check(environment_name == "azure-sweep",
      "the job runs on the environment azure-sweep: no approval, so it stops the group without a person")
check(job.get("permissions") == {"contents": "read", "id-token": "write"},
      "the job grants only contents: read (checkout) and id-token: write (OpenID Connect)")
check(0 < int(job.get("timeout-minutes") or 0) <= 15, "a short timeout: it only reads and stops")

env = sweep.get("env") or {}
check(env.get("RESOURCE_GROUP") == "${{ vars.AZURE_RESOURCE_GROUP }}" and env.get("CONTAINER_GROUP") == "fitlife",
      "it acts on the group fitlife in the repository variable AZURE_RESOURCE_GROUP, as deploy.yml does (#918)")
check("rg-fitlife-prod" not in sweep_text, "no rg-fitlife-prod constant (#918)")
check("secrets.AZURE_SUBSCRIPTION_ID" not in sweep_text,
      "it reads no AZURE_SUBSCRIPTION_ID secret: the subscriptions are AZURE_SUBSCRIPTION_IDS (#918)")

steps = job.get("steps") or []
login = step_named(steps, "Log in to Azure")
deploy_steps = next(iter((deploy.get("jobs") or {}).values()), {}).get("steps") or []
deploy_login = step_named(deploy_steps, "Log in to Azure")
check(re.fullmatch(r"azure/login@[0-9a-f]{40}", str(login.get("uses", ""))) is not None
      and login.get("uses") == deploy_login.get("uses"),
      "it logs in with the same azure/login as deploy.yml, pinned to a full commit SHA")
check((login.get("with") or {}).get("allow-no-subscriptions") is True and "subscription-id" not in (login.get("with") or {}),
      "the log-in names no subscription: the sweep sets each one in turn (#918)")

stop = step_named(steps, "Stop the container group")
run = str(stop.get("run", ""))
check(run.strip() == 'tools/ci/azure-sweep.sh "$AZURE_SUBSCRIPTION_IDS" "$RESOURCE_GROUP" "$CONTAINER_GROUP"',
      "the step runs tools/ci/azure-sweep.sh: the loop over the subscriptions, with azure-stop-plan.sh's decision for each")
check((stop.get("env") or {}).get("AZURE_SUBSCRIPTION_IDS") == "${{ vars.AZURE_SUBSCRIPTION_IDS }}",
      "it sweeps the subscriptions of the repository variable AZURE_SUBSCRIPTION_IDS, as deploy.yml deploys to (#918)")

sys.exit(1 if failures else 0)
PY
