#!/usr/bin/env bash
# Checks the milestone acceptance run (issue #694): milestone-acceptance.yml is started only by a person or an agent,
# calls the deploy of #651 with the commit it is given, and deploy.yml then runs the milestone's end-to-end
# collections after the smoke test and still stops the group.
# Usage: tools/ci/milestone-acceptance-workflow.test.sh   (from the repo root, or anywhere in the repo; exit 0 = all pass)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
test_report_needs_python3
set -uo pipefail

cd "$(git -C "$(dirname "$0")" rev-parse --show-toplevel)" || exit 2

python3 -I - \
  .github/workflows/milestone-acceptance.yml \
  .github/workflows/deploy.yml \
  tools/ci/milestone-collections.sh \
  tests/postman/environments/azure.postman_environment.json <<'PY'
import json
import os
import re
import sys
import yaml

milestone_path, deploy_path, script_path, environment_path = sys.argv[1:5]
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

check(os.path.isfile(milestone_path), f"{milestone_path} exists")
if failures:
    sys.exit(1)

milestone, milestone_on = load(milestone_path)
deploy, deploy_on = load(deploy_path)

# How it starts
check(set(milestone_on) == {"workflow_dispatch"},
      "it is started only by workflow_dispatch: nothing on a schedule, a push or a PR")
inputs = (milestone_on.get("workflow_dispatch") or {}).get("inputs") or {}
check(set(inputs) == {"ref", "collections"}, "its inputs are the commit (ref) and the milestone's collections")
check((inputs.get("ref") or {}).get("default") == "develop", "the commit is develop unless another is given")
check((inputs.get("collections") or {}).get("default") == "all", "every e2e collection runs unless some are named")

# Which commit
jobs = milestone.get("jobs") or {}
commit = jobs.get("commit") or {}
commit_steps = commit.get("steps") or []
checkout = next((s for s in commit_steps if str(s.get("uses", "")).startswith("actions/checkout@")), {})
resolve = next((s for s in commit_steps if "tools/ci/milestone-commit.sh" in str(s.get("run", ""))), {})
check("environment" not in commit and "secrets" not in yaml.safe_dump(commit),
      "the job that resolves the commit has no environment and reads no secret")
check("ref" not in (checkout.get("with") or {}) and (checkout.get("with") or {}).get("fetch-depth") == 0,
      "it checks out the run's own commit with the whole history, so the commit's own code can't vouch for itself")
check((resolve.get("env") or {}).get("REF") == "${{ inputs.ref }}",
      "tools/ci/milestone-commit.sh gets the commit through the environment, not pasted into the shell")
check((commit.get("outputs") or {}).get("sha") == "${{ steps." + str(resolve.get("id")) + ".outputs.sha }}",
      "the job hands on the full SHA it resolved")

# The call
call = jobs.get("deploy") or {}
check(call.get("uses") == "./.github/workflows/deploy.yml", "it calls the deploy of #651 (workflow_call)")
check(call.get("needs") in ("commit", ["commit"]) and "if" not in call, "only once the commit is resolved")
call_with = call.get("with") or {}
check(call_with.get("ref") == "${{ needs.commit.outputs.sha }}",
      "the deploy gets the resolved SHA, so what is approved is what is deployed")
check(call_with.get("collections") == "${{ inputs.collections || 'all' }}",
      "an emptied collections field still runs every collection: the run is never green without them")
check(call.get("secrets") == "inherit", "the called job can read the production secrets")
check(milestone.get("permissions") == {"contents": "read"}, "the workflow's permissions are contents: read")
check(call.get("permissions") == {"contents": "read", "id-token": "write"},
      "the call adds only id-token: write, for the Azure log-in")
check(commit.get("permissions") in (None, {"contents": "read"}), "the commit job writes nothing")
unpinned = [s["uses"] for job in jobs.values() for s in job.get("steps") or []
            if "uses" in s and not re.search(r"@[0-9a-f]{40}$", s["uses"])]
check(not unpinned, "every action is pinned to a full commit SHA (#149)")

# The deploy it calls
call_inputs = (deploy_on.get("workflow_call") or {}).get("inputs") or {}
check(set(call_inputs) == {"ref", "collections"}
      and all(i.get("type") == "string" and i.get("required") is True for i in call_inputs.values()),
      "deploy.yml can be called with a ref and the collections, both required")
job = (deploy.get("jobs") or {}).get("deploy") or {}
steps = job.get("steps") or []
names = [str(s.get("name", s.get("uses", ""))) for s in steps]
deploy_checkout = next((s for s in steps if str(s.get("uses", "")).startswith("actions/checkout@")), {})
check((deploy_checkout.get("with") or {}).get("ref") == "${{ inputs.ref || github.sha }}",
      "the deploy checks out the commit it is given, and a manual deploy still the run's own commit")

def position(name):
    return names.index(name) if name in names else -1

smoke = position("Smoke test (Newman)")
e2e = position("Milestone collections (Newman)")
check(0 <= smoke < e2e < len(steps) - 1, "the milestone collections run after the smoke test and before the stop")
step = steps[e2e] if e2e >= 0 else {}
check(step.get("if") == "inputs.collections != ''",
      "they run only when collections are asked for, and only after a green smoke test")
env = step.get("env") or {}
check(env.get("COLLECTIONS") == "${{ inputs.collections }}"
      and env.get("PUBLIC_URL") == "${{ steps.deploy.outputs.public_url }}",
      "they get the collection names and the deployed URL through the environment")
accounts = ["medlem", "traener", "admin"]
check(all(env.get(f"DEMO_{a.upper()}_PASSWORD") == "${{ secrets.DEMO_" + a.upper() + "_PASSWORD }}" for a in accounts),
      "they get the demo accounts' passwords from the production secrets")
check(str(step.get("run", "")).strip() == "tools/ci/milestone-collections.sh",
      "the step is the script tools/ci/milestone-collections.sh, which has its own test")
check(0 < int(step.get("timeout-minutes") or 0) <= 15,
      "a hanging collection is cut off well inside the job's timeout, so the stop still runs")
upload = next((s for s in steps[e2e + 1:] if (s.get("with") or {}).get("name") == "newman-e2e"), {}) if e2e >= 0 else {}
check(upload.get("if") == "always() && inputs.collections != ''",
      "their reports are uploaded as newman-e2e, also when a collection fails")
stop = steps[-1] if steps else {}
check(str(stop.get("name", "")).startswith("Stop the container group") and stop.get("if") == "always()",
      "the stop is still the last step and runs also when a collection fails (if: always())")

# The same Newman as the smoke test, and an account to log in as for each password
versions = set(re.findall(r"newman@[0-9.]+", yaml.safe_dump(steps[smoke] if smoke >= 0 else {})))
script = open(script_path, encoding="utf-8").read() if os.path.isfile(script_path) else ""
check(len(versions) == 1 and set(re.findall(r"newman@[0-9.]+", script)) == versions,
      "the collections run with the smoke test's Newman version")
with open(environment_path, encoding="utf-8") as f:
    values = {v.get("key"): v.get("value") for v in json.load(f).get("values", [])}
check(all(values.get(f"{a}Email") == f"{a}@fitlife.example" for a in accounts),
      "environments/azure has the e-mail address of each demo account")

sys.exit(1 if failures else 0)
PY
