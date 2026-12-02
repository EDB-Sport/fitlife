#!/usr/bin/env bash
# Checks .github/workflows/browser-tests.yml and tools/ci/browser-tests.sh for the rules of issue #764: the browser tests
# run in a workflow of their own that is not a required check, on the paths that can break the portal, nightly on
# develop and by hand; one run at a time per PR, 15 minutes at most, one retry in CI only; the trace and a screenshot
# uploaded on failure; Chromium cached on the Playwright package version; the compose stack always stopped.
# Usage: tools/ci/browser-tests-workflow.test.sh   (from anywhere in the repo; exit 0 = all pass)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
test_report_needs_python3
set -uo pipefail

cd "$(git -C "$(dirname "$0")" rev-parse --show-toplevel)" || exit 2
file=.github/workflows/browser-tests.yml
script=tools/ci/browser-tests.sh
failures=0

if [ ! -f "$file" ]; then
  echo "FAIL  $file does not exist"
  exit 1
fi

# 1. The workflow
python3 -I - "$file" <<'PY' || failures=$((failures + 1))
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
check(sorted(triggers) == ["pull_request", "schedule", "workflow_dispatch"],
      f"the triggers are pull_request, schedule and workflow_dispatch (found {sorted(triggers)})")
paths = (triggers.get("pull_request") or {}).get("paths")
check(paths == ["src/MemberPortal.Web/**", "src/IdentityService/**", "src/BookingService/**", "deploy/compose/**",
                "tests/MemberPortal.Browser.Tests/**"],
      f"pull_request runs only on the paths that can break the portal (found {paths})")
schedule = triggers.get("schedule") or []
check(len(schedule) == 1 and re.fullmatch(r"\d+ \d+ \* \* \*", str(schedule[0].get("cron", ""))) is not None,
      f"schedule runs once a night, on the default branch develop (found {schedule})")

concurrency = workflow.get("concurrency") or {}
check("github.workflow" in str(concurrency.get("group", "")) and concurrency.get("cancel-in-progress") is True,
      f"a new run cancels the one in progress (found {concurrency})")
check(workflow.get("permissions") == {"contents": "read"}, "permissions are contents: read")

jobs = workflow.get("jobs", {}) or {}
check(len(jobs) == 1, f"one job (found {list(jobs)})")
job = next(iter(jobs.values()), {}) or {}
check(job.get("timeout-minutes") == 15, f"the job stops after 15 minutes (found {job.get('timeout-minutes')})")
steps = job.get("steps") or []

for step in steps:
    if "uses" in step:
        check(re.fullmatch(r"[\w.-]+/[\w.-]+@[0-9a-f]{40}", str(step["uses"])) is not None, f"{step['uses']} is pinned to a full commit SHA")

runs = [step for step in steps if "tools/ci/browser-tests.sh" in str(step.get("run", ""))]
check(len(runs) == 1, "a step runs tools/ci/browser-tests.sh")

versions = [step for step in steps if "Microsoft.Playwright.NUnit" in str(step.get("run", "")) and step.get("id")]
caches = [step for step in steps if str(step.get("uses", "")).startswith("actions/cache@")]
check(len(versions) == 1, "a step reads the Playwright package version from Directory.Packages.props")
check(len(caches) == 1 and (caches[0].get("with") or {}).get("path") == "~/.cache/ms-playwright",
      "the browser cache ~/.cache/ms-playwright is restored")
if versions and caches:
    key = str((caches[0].get("with") or {}).get("key", ""))
    check(f"steps.{versions[0]['id']}.outputs.version" in key, f"the cache key is the Playwright package version (found {key})")

uploads = [step for step in steps if str(step.get("uses", "")).startswith("actions/upload-artifact@")]
check(len(uploads) == 1 and "failure()" in str(uploads[0].get("if", "")), "an artifact is uploaded on failure")
if uploads:
    path = str((uploads[0].get("with") or {}).get("path", ""))
    check("TestResults/**/trace.zip" in path and "TestResults/**/*.png" in path,
          f"the artifact holds the trace.zip and the screenshot from TestResults/ (found {path!r})")

check("required" not in (workflow.get("name") or ""), "the workflow is browser-tests, not a required check")
sys.exit(1 if failures else 0)
PY

# 2. The script, with docker, dotnet and pwsh stubbed: each call is logged, and `dotnet test` fails the first
# $FAIL_TESTS times.
pass() { echo "PASS  $1"; }
fail() { echo "FAIL  $1"; failures=$((failures + 1)); }
if [ ! -x "$script" ]; then
  fail "$script exists and is executable"
else
  stub_root=$(mktemp -d)
  trap 'rm -rf "$stub_root"' EXIT
  # The script writes .env next to .env.example: a copy, so the repo's deploy/compose/ is left alone
  mkdir -p "$stub_root/compose" && cp deploy/compose/.env.example "$stub_root/compose/"
  for tool in docker dotnet pwsh; do
    cat > "$stub_root/$tool" <<EOF
#!/usr/bin/env bash
echo "$tool \$* FITLIFE_BROWSER_TESTS=\${FITLIFE_BROWSER_TESTS:-}" >> "\$STUB_LOG"
if [ "$tool" = dotnet ] && [ "\${1:-}" = test ]; then
  n=\$((\$(cat "\$STUB_LOG.tests" 2>/dev/null || echo 0) + 1)); echo "\$n" > "\$STUB_LOG.tests"
  [ "\$n" -gt "\${FAIL_TESTS:-0}" ]
fi
EOF
    chmod +x "$stub_root/$tool"
  done
  run_script() { # run_script <name> <failing test runs>: the log in $stub_root/<name>.log, the exit code in $status
    log="$stub_root/$1.log"
    (export STUB_LOG="$log" FAIL_TESTS="$2" PATH="$stub_root:$PATH" BROWSER_TESTS_COMPOSE_DIR="$stub_root/compose"; "$script" >/dev/null 2>&1)
    status=$?
  }

  run_script green 0
  [ "$status" -eq 0 ] && pass "a green run exits 0" || fail "a green run exits 0 (exit $status)"
  grep -q '^docker compose up -d --wait' "$log" && pass "the script starts the compose stack" || fail "the script starts the compose stack"
  grep -q '^pwsh .*playwright.ps1 install --with-deps chromium' "$log" && pass "the script installs Chromium" || fail "the script installs Chromium"
  grep -q '^dotnet test tests/MemberPortal.Browser.Tests .*FITLIFE_BROWSER_TESTS=1$' "$log" && pass "the tests run with FITLIFE_BROWSER_TESTS=1" || fail "the tests run with FITLIFE_BROWSER_TESTS=1"
  grep -q '^dotnet test .*NUnit.WorkDirectory=.*TestResults' "$log" && pass "traces go to TestResults/" || fail "traces go to TestResults/"
  [ "$(tail -1 "$log" | cut -d' ' -f1-4)" = "docker compose down -v" ] && pass "the stack is stopped with down -v at the end" || fail "the stack is stopped with down -v at the end"
  [ "$(grep -c '^dotnet test' "$log")" -eq 1 ] && pass "a green run runs the tests once" || fail "a green run runs the tests once"

  run_script retry 1
  [ "$status" -eq 0 ] && pass "a failure that passes on the one retry exits 0" || fail "a failure that passes on the one retry exits 0 (exit $status)"
  [ "$(grep -c '^dotnet test' "$log")" -eq 2 ] && pass "a failed run is tried once more" || fail "a failed run is tried once more"

  run_script red 2
  [ "$status" -ne 0 ] && pass "two failed runs fail the script" || fail "two failed runs fail the script"
  [ "$(grep -c '^dotnet test' "$log")" -eq 2 ] && pass "there is only one retry" || fail "there is only one retry"
  [ "$(tail -1 "$log" | cut -d' ' -f1-4)" = "docker compose down -v" ] && pass "a failed run stops the stack too" || fail "a failed run stops the stack too"
fi

exit $(( failures > 0 ))
