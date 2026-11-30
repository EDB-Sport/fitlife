#!/usr/bin/env bash
# Checks azure-sweep.yml (issue #651): every 12 hours, and by hand, it stops the Azure container group if it is left
# running, unless a deploy finished less than 30 minutes ago. The workflow never runs on a PR, so this static check
# (with actionlint, tools/ci/static-check.sh, and tools/ci/azure-stop-plan.test.sh for the decision) is its proof.
# Usage: tools/ci/azure-sweep-workflow.test.sh   (from the repo root, or anywhere in the repo; exit 0 = all pass)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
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
check(env.get("RESOURCE_GROUP") == "rg-fitlife-prod" and env.get("CONTAINER_GROUP") == "fitlife",
      "it acts on rg-fitlife-prod/fitlife")

steps = job.get("steps") or []
login = step_named(steps, "Log in to Azure")
deploy_steps = next(iter((deploy.get("jobs") or {}).values()), {}).get("steps") or []
deploy_login = step_named(deploy_steps, "Log in to Azure")
check(re.fullmatch(r"azure/login@[0-9a-f]{40}", str(login.get("uses", ""))) is not None
      and login.get("uses") == deploy_login.get("uses"),
      "it logs in with the same azure/login as deploy.yml, pinned to a full commit SHA")

stop = step_named(steps, "Stop the container group")
run = str(stop.get("run", ""))
check("tools/ci/azure-stop-plan.sh sweep" in run,
      "the decision is tools/ci/azure-stop-plan.sh, not shell in the workflow")
check("instanceView.state" in run and "az deployment group list" in run,
      "it reads the group's state and when the last deploy finished")
check('az container stop --resource-group "$RESOURCE_GROUP" --name "$CONTAINER_GROUP"' in run,
      "it stops the group with az container stop")
check("::notice" in run, "its run log says what it decided")

sys.exit(1 if failures else 0)
PY
