#!/usr/bin/env bash
# Checks .github/workflows/browser-tests.yml and tools/ci/browser-tests.sh for the rules of issues #764, #1209 and
# #1380: the browser tests run in a workflow of their own that is not a required check, on a pull request only when it
# has the label run-browser-tests (#1209), nightly on develop and by hand, never on push; one run at a time per PR, 15
# minutes at most, one retry in CI only; the trace and a screenshot uploaded on failure; Chromium cached on the
# Playwright package version; the compose stack always stopped; the `.env` it creates raises the log-in burst, so the
# flows' log-ins don't get 429 (#964); the .debs the system packages install downloads are cached and put back into
# apt's archive directory, so a slow apt mirror isn't on the nightly's path (#1380); a passing job uploads the
# reserve-and-cancel flow's screenshots as browser-flow-screenshots, for the Pages site (#1379); every job, passing or
# failing, uploads the tests' trx and html report as browser-test-report (#1383).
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
pull_request = triggers.get("pull_request") or {}
check(pull_request.get("types") == ["labeled", "synchronize"],
      f"pull_request starts on labeled and synchronize only (found {pull_request.get('types')})")
check("paths" not in pull_request, f"pull_request has no paths filter: the label decides (found {pull_request.get('paths')})")
schedule = triggers.get("schedule") or []
check(len(schedule) == 1 and re.fullmatch(r"\d+ \d+ \* \* \*", str(schedule[0].get("cron", ""))) is not None,
      f"schedule runs once a night, on the default branch develop (found {schedule})")

concurrency = workflow.get("concurrency") or {}
check("github.workflow" in str(concurrency.get("group", "")) and concurrency.get("cancel-in-progress") is True,
      f"a new run cancels the one in progress (found {concurrency})")

# A small evaluator for the GitHub expressions the workflow uses (==, !=, &&, ||, !, contains, github.* lookups)
def evaluate(expression, github):
    def lookup(path):
        value = github
        for part in path.split(".")[1:]:
            if part == "*":
                continue
            if isinstance(value, list):
                value = [item.get(part) for item in value]
            else:
                value = (value or {}).get(part) if isinstance(value, dict) else None
        return value
    def contains(haystack, needle):
        return needle in (haystack or [])
    python = re.sub(r"github(\.[\w*-]+)+", lambda m: f"lookup({m.group(0)!r})", expression)
    python = python.replace("&&", " and ").replace("||", " or ")
    python = re.sub(r"!(?!=)", " not ", python)
    return eval(python, {"__builtins__": {}}, {"lookup": lookup, "contains": contains, "true": True, "false": False})

def interpolate(template, github):
    return re.sub(r"\$\{\{(.*?)\}\}", lambda m: str(evaluate(m.group(1), github)), str(template))

def event(name, action=None, label=None, labels=(), number=7):
    github = {"workflow": "browser-tests", "event_name": name, "ref": "refs/heads/develop", "run_id": 900 + len(labels),
              "event": {}}
    if name == "pull_request":
        github["ref"] = f"refs/pull/{number}/merge"
        github["event"] = {"action": action, "pull_request": {"number": number, "labels": [{"name": n} for n in labels]}}
        if label:
            github["event"]["label"] = {"name": label}
            github["run_id"] += 50
    return github

job_if = str(((workflow.get("jobs") or {}).get("browser-tests") or {}).get("if", "true")).replace("${{", "").replace("}}", "")
runs_on = lambda github: bool(evaluate(job_if, github))
check(runs_on(event("schedule")), "the nightly schedule runs the job")
check(runs_on(event("workflow_dispatch")), "a run by hand (workflow_dispatch) runs the job")
check(runs_on(event("pull_request", "labeled", "run-browser-tests", ["run-browser-tests"])),
      "putting the label run-browser-tests on a PR runs the job")
check(runs_on(event("pull_request", "synchronize", labels=["run-browser-tests"])),
      "a push to a PR with the label run-browser-tests runs the job")
check(not runs_on(event("pull_request", "synchronize", labels=["feature"])),
      "a push to a PR without the label does not run the job")
check(not runs_on(event("pull_request", "labeled", "feature", ["feature"])),
      "another label on a PR without run-browser-tests does not run the job")
check(not runs_on(event("pull_request", "labeled", "feature", ["feature", "run-browser-tests"])),
      "another label on a PR that has run-browser-tests does not run the job again")

group = concurrency.get("group", "")
running = interpolate(group, event("pull_request", "labeled", "run-browser-tests", ["run-browser-tests"]))
check(interpolate(group, event("pull_request", "synchronize", labels=["run-browser-tests"])) == running,
      "a push to the labelled PR cancels its run in progress")
check(interpolate(group, event("pull_request", "labeled", "feature", ["feature", "run-browser-tests"])) != running,
      "another label on the PR does not cancel its run in progress")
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
check(len(caches) == 2, f"two caches: the Playwright browsers and the apt archives (found {len(caches)})")
browser_caches = [step for step in caches if "ms-playwright" in str((step.get("with") or {}).get("path", ""))]
apt_caches = [step for step in caches if "browser-tests-apt" in str((step.get("with") or {}).get("path", ""))]
check(len(browser_caches) == 1 and (browser_caches[0].get("with") or {}).get("path") == "~/.cache/ms-playwright",
      "the browser cache ~/.cache/ms-playwright is restored")
check(len(apt_caches) == 1 and (apt_caches[0].get("with") or {}).get("path") == "~/.cache/browser-tests-apt",
      "the apt packages are cached in ~/.cache/browser-tests-apt (#1380)")
if versions and browser_caches:
    key = str((browser_caches[0].get("with") or {}).get("key", ""))
    check(f"steps.{versions[0]['id']}.outputs.version" in key, f"the cache key is the Playwright package version (found {key})")
if apt_caches:
    apt_with = apt_caches[0].get("with") or {}
    apt_key = str(apt_with.get("key", ""))
    apt_restore = str(apt_with.get("restore-keys", ""))
    if versions:
        check(f"steps.{versions[0]['id']}.outputs.version" in apt_key,
              f"the apt cache key names the Playwright package version (found {apt_key})")
        check(f"steps.{versions[0]['id']}.outputs.version" in apt_restore,
              f"the apt cache restores the previous run's cache by the Playwright package version (found {apt_restore!r})")
    check("github.run_id" in apt_key,
          f"a new apt cache is saved each run, so an updated package is kept (found {apt_key})")
    # The cached .debs go into apt's archive directory before the script installs the system packages, and the .debs
    # the run downloaded are kept for the next run. The copy-out runs after the script, before actions/cache's post
    # step saves; that step runs only when the job succeeds (#1380).
    copy_in = [step for step in steps if "cp ~/.cache/browser-tests-apt/*.deb /var/cache/apt/archives/" in str(step.get("run", ""))]
    copy_out = [step for step in steps if "cp /var/cache/apt/archives/*.deb ~/.cache/browser-tests-apt/" in str(step.get("run", ""))]
    if runs:
        check(len(copy_in) == 1 and steps.index(apt_caches[0]) < steps.index(copy_in[0]) < steps.index(runs[0]),
              "the cached apt packages are put in /var/cache/apt/archives before tools/ci/browser-tests.sh runs")
        check(len(copy_out) == 1 and steps.index(runs[0]) < steps.index(copy_out[0]),
              "the .debs the run downloaded are kept for the next run")

uploads = [step for step in steps if str(step.get("uses", "")).startswith("actions/upload-artifact@")]
on_failure = [step for step in uploads if "failure()" in str(step.get("if", ""))]
check(len(on_failure) == 1, "an artifact is uploaded on failure")
if on_failure:
    path = str((on_failure[0].get("with") or {}).get("path", ""))
    check("TestResults/**/trace.zip" in path and "TestResults/**/*.png" in path,
          f"the artifact holds the trace.zip and the screenshot from TestResults/ (found {path!r})")
# The reserve-and-cancel flow's screenshots, for the Pages site (#1379): only when the job passes
on_success = [step for step in uploads if "success()" in str(step.get("if", ""))]
check(len(uploads) == 3 and len(on_success) == 1, f"one more artifact is uploaded, when the job passes (found {len(uploads)} uploads)")
if on_success:
    upload_with = on_success[0].get("with") or {}
    check(upload_with.get("name") == "browser-flow-screenshots",
          f"the artifact on success is browser-flow-screenshots (found {upload_with.get('name')!r})")
    check(str(upload_with.get("path", "")).strip() == "TestResults/flow-screenshots/",
          f"it holds TestResults/flow-screenshots/, where the flow writes its screenshots (found {upload_with.get('path')!r})")

# The browser tests' own report, for the Pages site (#1383): the trx and html files, whether the job passes or fails
always = [step for step in uploads if "always()" in str(step.get("if", ""))]
check(len(always) == 1, f"one artifact is uploaded whether the job passes or fails (found {len(always)})")
if always:
    report_with = always[0].get("with") or {}
    report_path = str(report_with.get("path", ""))
    check(report_with.get("name") == "browser-test-report",
          f"that artifact is browser-test-report (found {report_with.get('name')!r})")
    check("TestResults/browser-tests.trx" in report_path and "TestResults/browser-tests.html" in report_path,
          f"it holds TestResults/browser-tests.trx and TestResults/browser-tests.html (found {report_path!r})")

check("required" not in (workflow.get("name") or ""), "the workflow is browser-tests, not a required check")
sys.exit(1 if failures else 0)
PY

# 2. The script, with docker, dotnet and pwsh stubbed: each call is logged, and `dotnet test` fails the first
# $FAIL_TESTS times.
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
  # The .env the script creates raises the log-in burst (#964), as api-tests.sh does for its collections (#556): the
  # flows log in more often than .env.example's burst of 10 covers before the minute refills, so the later log-ins
  # would get 429 from the gateway.
  example_burst=$(sed -n 's/^LOGIN_RATE_BURST=//p' "$stub_root/compose/.env.example")
  burst=$(sed -n 's/^LOGIN_RATE_BURST=//p' "$stub_root/compose/.env" 2>/dev/null)
  if [ -n "$burst" ] && [ "$burst" -gt "$example_burst" ] 2>/dev/null; then
    pass "the .env the script creates raises LOGIN_RATE_BURST above .env.example's $example_burst (found $burst)"
  else
    fail "the .env the script creates raises LOGIN_RATE_BURST above .env.example's $example_burst (found '${burst:-}')"
  fi
  if diff -q <(grep -v -e '^LOGIN_RATE_BURST=' -e '^$' "$stub_root/compose/.env.example") <(grep -v -e '^LOGIN_RATE_BURST=' -e '^$' "$stub_root/compose/.env") >/dev/null 2>&1; then
    pass "the rest of the .env the script creates is .env.example"
  else
    fail "the rest of the .env the script creates is .env.example"
  fi
  grep -q '^docker compose up -d --wait' "$log" && pass "the script starts the compose stack" || fail "the script starts the compose stack"
  grep -q '^pwsh .*playwright.ps1 install chromium' "$log" && pass "the script installs Chromium without --with-deps (#1380)" || fail "the script installs Chromium without --with-deps (#1380)"
  grep -q '^pwsh .*playwright.ps1 install-deps chromium' "$log" && pass "the script installs Chromium's system packages (#1380)" || fail "the script installs Chromium's system packages (#1380)"
  grep -q '^dotnet test tests/MemberPortal.Browser.Tests .*FITLIFE_BROWSER_TESTS=1$' "$log" && pass "the tests run with FITLIFE_BROWSER_TESTS=1" || fail "the tests run with FITLIFE_BROWSER_TESTS=1"
  grep -q '^dotnet test .*NUnit.WorkDirectory=.*TestResults' "$log" && pass "traces go to TestResults/" || fail "traces go to TestResults/"
  # The report for the Pages site (#1383): a trx and an html file in TestResults/, next to the traces
  grep -q '^dotnet test .*--logger trx;LogFileName=browser-tests.trx .*--logger html;LogFileName=browser-tests.html .*--results-directory .*/TestResults ' "$log" &&
    pass "the tests write TestResults/browser-tests.trx and TestResults/browser-tests.html" ||
    fail "the tests write TestResults/browser-tests.trx and TestResults/browser-tests.html"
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
