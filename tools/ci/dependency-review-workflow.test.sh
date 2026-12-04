#!/usr/bin/env bash
# Checks .github/workflows/dependency-review.yml for the rules of issue #769: the Dependency Review action runs on every
# pull_request, with no paths filter (so the check can be made required later without sticking at "Expected"), pinned
# to a commit SHA, with contents: read and nothing more, and a bounded run time.
# Usage: tools/ci/dependency-review-workflow.test.sh   (from anywhere in the repo; exit 0 = all pass)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
test_report_needs_python3
set -uo pipefail

cd "$(git -C "$(dirname "$0")" rev-parse --show-toplevel)" || exit 2
file=.github/workflows/dependency-review.yml

if [ ! -f "$file" ]; then
  echo "FAIL  $file does not exist"
  exit 1
fi

python3 -I - "$file" <<'PY'
import re
import sys
import yaml

with open(sys.argv[1], encoding="utf-8") as f:
    text = f.read()
workflow = yaml.safe_load(text)

failures = []

def check(ok, message):
    print(("PASS  " if ok else "FAIL  ") + message)
    if not ok:
        failures.append(message)

triggers = workflow.get(True, workflow.get("on", {}))  # YAML reads a bare `on` as True
if not isinstance(triggers, dict):
    triggers = {name: None for name in ([triggers] if isinstance(triggers, str) else triggers or [])}
check(list(triggers) == ["pull_request"], f"the only trigger is pull_request (found {list(triggers)})")
filters = sorted(set(triggers.get("pull_request") or {}) & {"paths", "paths-ignore", "branches", "branches-ignore"})
check(not filters, f"pull_request has no paths or branches filter (found {filters})")

check(workflow.get("permissions") == {"contents": "read"}, "permissions are contents: read")
check(not re.search(r"\b(contents|pull-requests|issues|security-events):\s*write", text), "no job asks for a write permission")

jobs = workflow.get("jobs", {}) or {}
reviews = [(name, step) for name, job in jobs.items() for step in (job.get("steps") or [])
           if str(step.get("uses", "")).startswith("actions/dependency-review-action@")]
check(len(reviews) == 1, f"actions/dependency-review-action is used once (found {len(reviews)})")
for name, step in reviews:
    check(re.fullmatch(r"actions/dependency-review-action@[0-9a-f]{40}", str(step["uses"])) is not None,
          "the action is pinned to a full commit SHA")
    timeout = (jobs[name] or {}).get("timeout-minutes")
    check(isinstance(timeout, int) and 0 < timeout <= 10,
          f"job {name} stops within 10 minutes, the owner's limit (timeout-minutes: {timeout})")

sys.exit(1 if failures else 0)
PY
