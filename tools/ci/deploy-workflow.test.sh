#!/usr/bin/env bash
# Checks how deploy.yml is started and how it ends (issues #319 and #651). A deploy happens only on request:
# workflow_dispatch, nothing else, and release.yml no longer calls it (owner's answer to #653). Every deploy stops
# the container group 30 minutes after it started, also when an earlier step failed, so nothing stays up.
# Usage: tools/ci/deploy-workflow.test.sh   (from the repo root, or anywhere in the repo; exit 0 = all pass)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
test_report_needs_python3
set -uo pipefail

cd "$(git -C "$(dirname "$0")" rev-parse --show-toplevel)" || exit 2

python3 -I - .github/workflows/deploy.yml .github/workflows/release.yml <<'PY'
import glob
import sys
import yaml

deploy_path, release_path = sys.argv[1], sys.argv[2]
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

deploy, deploy_on = load(deploy_path)
release, _ = load(release_path)

check(set(deploy_on) == {"workflow_dispatch", "workflow_call"},
      "deploy.yml is started only on request: workflow_dispatch (a person or an agent with gh workflow run), or "
      "called by the milestone acceptance run (#694); no push, schedule or workflow_run (#651)")
dispatch_inputs = (deploy_on.get("workflow_dispatch") or {}).get("inputs") or {}
version_inputs = ["booking_tag", "membership_tag", "identity_tag", "ui_tag", "notification_tag", "mcp_tag", "training_tag"]
check(all(name in dispatch_inputs for name in version_inputs) and "service_tag" not in dispatch_inputs,
      "a manual deploy can still name the version of each image (the rollback): " + ", ".join(version_inputs))
check(all(not (dispatch_inputs.get(name) or {}).get("required") for name in version_inputs),
      "none of them is required: an empty one means the newest release (tools/ci/deploy-versions.sh)")

deploy_job = (deploy.get("jobs") or {}).get("deploy") or {}
steps = {step.get("name"): step for step in deploy_job.get("steps") or []}

# Whichever subscription still has credit (#654): no subscription or group is fixed in the workflow.
with open(deploy_path, encoding="utf-8") as f:
    deploy_text = f.read()
check(all(name in dispatch_inputs and not dispatch_inputs[name].get("required")
          for name in ["subscription_id", "resource_group"]),
      "a manual deploy can name the subscription and the resource group; neither is required")
check((deploy.get("env") or {}).get("RESOURCE_GROUP") == "${{ inputs.resource_group || vars.AZURE_RESOURCE_GROUP }}"
      and "rg-fitlife-prod" not in deploy_text,
      "the resource group is the input, else the repository variable AZURE_RESOURCE_GROUP; no rg-fitlife-prod constant")
check("secrets.AZURE_SUBSCRIPTION_ID" not in deploy_text,
      "it doesn't read the AZURE_SUBSCRIPTION_ID secret")
# Each subscription has its own identity (#1387): no azure/login with one identity for all of them.
check(not any(str(step.get("uses", "")).startswith("azure/login") for step in deploy_job.get("steps") or [])
      and "secrets.AZURE_CLIENT_ID " not in deploy_text and "secrets.AZURE_CLIENT_ID}" not in deploy_text,
      "no azure/login with the one AZURE_CLIENT_ID secret: each subscription is logged in with its own identity")
choose = steps.get("Choose the Azure subscription") or {}
step_names = [step.get("name") for step in deploy_job.get("steps") or []]
check("Choose the Azure subscription" in step_names
      and all(step_names.index("Choose the Azure subscription") < step_names.index(name)
              for name in ["Pin the Bicep CLI", "What-if"] if name in step_names),
      "the subscription is chosen, and logged in to, before the first az command")
check("tools/ci/azure-subscription.sh" in (choose.get("run") or "")
      and 'az account set --subscription "$subscription"' in (choose.get("run") or "")
      and (choose.get("env") or {}) == {"INPUT_SUBSCRIPTION_ID": "${{ inputs.subscription_id }}",
                                        "AZURE_SUBSCRIPTION_IDS": "${{ vars.AZURE_SUBSCRIPTION_IDS }}",
                                        "AZURE_CLIENT_IDS": "${{ vars.AZURE_CLIENT_IDS }}",
                                        "AZURE_TENANT_ID": "${{ secrets.AZURE_TENANT_ID }}"},
      "the choice is tools/ci/azure-subscription.sh over the input and AZURE_SUBSCRIPTION_IDS, with the environment's "
      "AZURE_CLIENT_IDS (one deploy identity per subscription, #1387)")

# The lookup is a script with its own test (#371), not shell in the workflow.
versions = steps.get("Choose image versions") or {}
check("tools/ci/deploy-versions.sh" in (versions.get("run") or "") and "git describe" not in (versions.get("run") or ""),
      "the version lookup is tools/ci/deploy-versions.sh, not shell in the workflow")
check(all((versions.get("env") or {}).get("INPUT_" + name.upper()) == "${{ inputs." + name + " }}" for name in version_inputs),
      "the script gets the typed-in versions as " + ", ".join("INPUT_" + name.upper() for name in version_inputs))

# main.bicepparam reads the demo passwords from the environment: what-if and deploy both need them.
demo_secrets = ["DEMO_MEDLEM_PASSWORD", "DEMO_TRAENER_PASSWORD", "DEMO_ADMIN_PASSWORD"]
for step_name in ["What-if", "Deploy"]:
    step_env = (steps.get(step_name) or {}).get("env") or {}
    check(all(step_env.get(name) == "${{ secrets." + name + " }}" for name in demo_secrets),
          f"the {step_name} step gets {', '.join(demo_secrets)} from the production secrets")
    # Grafana's admin password (#277): main.bicepparam reads GRAFANA_ADMIN_PASSWORD, a production secret.
    check(step_env.get("GRAFANA_ADMIN_PASSWORD") == "${{ secrets.GRAFANA_ADMIN_PASSWORD }}",
          f"the {step_name} step gets GRAFANA_ADMIN_PASSWORD from the production secrets (#277)")
    # Glemt adgangskode in production (#1285, ADR 012): the Gmail app password is a production secret, the address a
    # production variable, so the address isn't committed.
    check(step_env.get("SMTP_PASSWORD") == "${{ secrets.SMTP_PASSWORD }}",
          f"the {step_name} step gets SMTP_PASSWORD from the production secrets (#1285)")
    check(step_env.get("SMTP_USERNAME") == "${{ vars.SMTP_USERNAME }}",
          f"the {step_name} step gets SMTP_USERNAME from the production variables (#1285)")

# The payment provider mock's address (#762) is a repository variable, not a file: what-if and deploy both need it.
for step_name in ["What-if", "Deploy"]:
    step_env = (steps.get(step_name) or {}).get("env") or {}
    check(step_env.get("PAYMENT_PROVIDER_MOCK_URL") == "${{ vars.PAYMENT_PROVIDER_MOCK_URL }}",
          f"the {step_name} step gets PAYMENT_PROVIDER_MOCK_URL from the repository variable (#762)")
# Without it the deploy goes on with no monthly charge, so the run log says so.
warning = steps.get("Warn when there is no payment provider mock") or {}
check(str(warning.get("if", "")).strip() == "vars.PAYMENT_PROVIDER_MOCK_URL == ''"
      and "::warning" in (warning.get("run") or "") and "PAYMENT_PROVIDER_MOCK_URL" in (warning.get("run") or ""),
      "a deploy without PAYMENT_PROVIDER_MOCK_URL says in its run log that Membership can't charge (#762)")

# The smoke test logs in as the Medlem demo account. The password is written to a globals file at run time:
# on the command line it would show in the runner's process list.
smoke = steps.get("Smoke test (Newman)") or {}
smoke_run = smoke.get("run") or ""
check((smoke.get("env") or {}).get("DEMO_MEDLEM_PASSWORD") == "${{ secrets.DEMO_MEDLEM_PASSWORD }}",
      "the smoke test gets the Medlem password from the secret DEMO_MEDLEM_PASSWORD")
check("--globals" in smoke_run and "medlemPassword=" not in smoke_run and "serviceBasePath" not in smoke_run,
      "the smoke test reads the password from a globals file, not from the command line")

# After thin-slice, the smoke test runs e2e/booking-flow against Azure, and a failure of it fails the deploy (#944).
runs = {}
for part in smoke_run.split("npx --yes newman@")[1:]:
    command = part.split("\n\n")[0]
    runs[command.split()[2] if len(command.split()) > 2 else ""] = (smoke_run.index(part), command)
thin_slice = runs.get("tests/postman/smoke/thin-slice.postman_collection.json")
booking_flow = runs.get("tests/postman/e2e/booking-flow.postman_collection.json")
check(thin_slice is not None and booking_flow is not None and thin_slice[0] < booking_flow[0],
      "the smoke test runs e2e/booking-flow after smoke/thin-slice")
booking_command = booking_flow[1] if booking_flow else ""
check("--environment tests/postman/environments/azure.postman_environment.json" in booking_command
      and '--globals "$globals"' in booking_command and '--env-var "baseUrl=$PUBLIC_URL"' in booking_command,
      "e2e/booking-flow runs with the azure environment, the public URL and the globals file with the password")
check("--reporter-junit-export newman/booking-flow.xml" in booking_command,
      "its JUnit report goes to newman/, so it is uploaded with the smoke report (newman-smoke)")
check("set -euo pipefail" in smoke_run and "|| true" not in smoke_run and not smoke.get("continue-on-error"),
      "a failing request or assertion of either collection fails the step")
with open(deploy_path, encoding="utf-8") as f:
    deploy_text = f.read()
check("e2e/booking-flow join this step as they are written" not in deploy_text,
      "the comment above the smoke test no longer says e2e/booking-flow is still to come")
environment = deploy_job.get("environment")
environment_name = environment.get("name") if isinstance(environment, dict) else environment
check(environment_name == "production", "the deploy job still waits for the production approval")
check("workflow_run" not in yaml.safe_dump(deploy_job),
      "the deploy job reads nothing from a workflow_run event")

check("concurrency" in deploy_job, "one deploy at a time")

# A deploy never stays up (#651): the group stops 30 minutes after the deploy started, without a person. The stop
# is the job's last step, not a job of its own: every job on the production environment waits for an approval.
step_list = deploy_job.get("steps") or []
started = steps.get("Note when the deploy starts") or {}
check(step_list and step_list[0].get("name") == "Note when the deploy starts" and "date +%s" in (started.get("run") or ""),
      "the first step notes when the deploy started, in seconds")
stop = step_list[-1] if step_list else {}
stop_run = stop.get("run") or ""
check(str(stop.get("name", "")).startswith("Stop the container group"), "the job's last step stops the container group")
check(str(stop.get("if", "")).strip() == "always()",
      "the stop runs even when the deploy, the wait or the smoke test failed (if: always())")
check("tools/ci/azure-stop-plan.sh wait" in stop_run and "sleep" in stop_run,
      "it waits as long as tools/ci/azure-stop-plan.sh says, so the group stops 30 minutes after the start")
check('az container stop --resource-group "$RESOURCE_GROUP" --name "$CONTAINER_GROUP"' in stop_run,
      "it stops the group with az container stop")
check("::notice" in stop_run and "date -u" in stop_run, "its run log says when it stopped what")
check(int(deploy_job.get("timeout-minutes") or 0) >= 45,
      "the job's timeout leaves room for the 30 minutes up plus the deploy itself")
check((deploy.get("env") or {}).get("CONTAINER_GROUP") == "fitlife", "it acts on the container group fitlife")

callers = [name for name, job in (release.get("jobs") or {}).items()
           if job.get("uses") == "./.github/workflows/deploy.yml"]
check(not callers, "release.yml has no job that calls deploy.yml: a release no longer starts a deploy (#653)")
# A caller must be as much on request as deploy.yml itself, or #651 is lost through the back door (#694).
automatic = []
for path in sorted(glob.glob(".github/workflows/*.yml")):
    workflow, workflow_on = load(path)
    calls = any(job.get("uses") == "./.github/workflows/deploy.yml" for job in (workflow.get("jobs") or {}).values())
    if calls and set(workflow_on) != {"workflow_dispatch"}:
        automatic.append(path)
check(not automatic, "every workflow that calls deploy.yml is started only by workflow_dispatch: " + ", ".join(automatic))

sys.exit(1 if failures else 0)
PY
