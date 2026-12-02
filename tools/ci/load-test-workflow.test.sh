#!/usr/bin/env bash
# Checks .github/workflows/load-test.yml and tests/load/booking-reserve.js for the rules of issue #981: the k6 load test
# runs by hand only, with a pinned grafana/k6 image (ADR 004) against the compose stack, uploads its summary and stops
# the stack; its thresholds fail the run on more reservations than seats, a 5xx, another refusal than ClassSessionFull
# or ConcurrentChange, and a p95 of the reserve call of 2 s or more. It is no part of ci.yml.
# Usage: tools/ci/load-test-workflow.test.sh   (from anywhere in the repo; exit 0 = all pass)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

cd "$(git -C "$(dirname "$0")" rev-parse --show-toplevel)" || exit 2
workflow=.github/workflows/load-test.yml
script=tests/load/booking-reserve.js

for file in "$workflow" "$script"; do
  if [ ! -f "$file" ]; then
    echo "FAIL  $file does not exist"
    exit 1
  fi
done

# Without PyYAML: skip on a laptop, fail in CI (CI=true on GitHub Actions), so ci-scripts never passes untested (#449)
if ! python3 -I -c 'import yaml' 2>/dev/null; then
  if [ "${CI:-}" = true ]; then
    echo "FAIL  PyYAML is not installed, so this test can't run in CI (pip install pyyaml)"
    exit 1
  fi
  echo "SKIP: PyYAML not installed (pip install pyyaml)"
  exit 0
fi

python3 -I - "$workflow" "$script" .github/workflows/ci.yml <<'PY'
import re
import sys
import yaml

with open(sys.argv[1], encoding="utf-8") as f:
    workflow = yaml.safe_load(f)
with open(sys.argv[2], encoding="utf-8") as f:
    script = f.read()
with open(sys.argv[3], encoding="utf-8") as f:
    ci = f.read()

failures = []

def check(ok, message):
    print(("PASS  " if ok else "FAIL  ") + message)
    if not ok:
        failures.append(message)

triggers = workflow.get(True, workflow.get("on", {}))  # YAML reads a bare `on` as True
check(list(triggers) == ["workflow_dispatch"], f"the only trigger is workflow_dispatch (found {list(triggers)})")
check(workflow.get("permissions") == {"contents": "read"}, "permissions are contents: read")
check("load-test" not in ci and "tests/load" not in ci, "ci.yml has no load test")

jobs = workflow.get("jobs", {}) or {}
check(len(jobs) == 1, f"one job (found {list(jobs)})")
job = next(iter(jobs.values()), {}) or {}
steps = job.get("steps") or []

def index_of(text):
    return next((i for i, step in enumerate(steps) if text in str(step.get("run", ""))), None)

image = str((job.get("env") or {}).get("K6_IMAGE", ""))
check(re.fullmatch(r"grafana/k6:\d+\.\d+\.\d+", image) is not None, f"K6_IMAGE is grafana/k6 at a full version (found {image!r})")
start = index_of("docker compose up -d --wait")
run = index_of("tests/load/booking-reserve.js")
check(None not in (start, run) and start < run, "the compose stack starts before k6 runs")
check(run is not None and '"$K6_IMAGE" run' in steps[run]["run"], "k6 runs in the pinned image")

uploads = [step for step in steps if str(step.get("uses", "")).startswith("actions/upload-artifact@")]
check(len(uploads) == 1 and "!cancelled()" in str(uploads[0].get("if", "")), "the summary is uploaded, also after a failed run")
check(len(uploads) == 1 and str((uploads[0].get("with") or {}).get("path", "")).startswith("load-results"), "the artifact holds load-results/")
last = steps[-1] if steps else {}
check("docker compose down -v" in str(last.get("run", "")) and "always()" in str(last.get("if", "")), "the last step always stops the stack")

def constant(name):
    match = re.search(rf"^const {name} = (\d+);", script, re.MULTILINE)
    return int(match.group(1)) if match else None

members, capacity, limit = constant("MEMBERS"), constant("CAPACITY"), constant("P95_LIMIT_MS")
check(None not in (members, capacity) and members > capacity > 0, f"more members than seats (found {members} and {capacity})")
check(limit == 2000, f"the p95 limit is 2000 ms, TO-BE-kontekst §5 (found {limit})")
for threshold in [
    "reservations_made: ['count>0', `count<=${CAPACITY}`]",
    "stored_reservations: ['count>0', `count<=${CAPACITY}`]",
    "server_errors: ['count==0']",
    "unexpected_answers: ['count==0']",
    "'http_req_duration{name:reserve}': [`p(95)<${P95_LIMIT_MS}`]",
    "'http_reqs{name:reserve}': [`count==${MEMBERS}`]",
]:
    check(threshold in script, f"the threshold {threshold}")
refusals = re.findall(r"new Counter\('refused_\w+'\)", script)
codes = re.findall(r"^  (\w+): new Counter\('refused_", script, re.MULTILINE)
check(sorted(codes) == ["ClassSessionFull", "ConcurrentChange"] and len(refusals) == 2,
      f"the only allowed refusals are ClassSessionFull and ConcurrentChange (found {codes})")

sys.exit(1 if failures else 0)
PY
