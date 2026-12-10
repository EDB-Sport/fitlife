#!/usr/bin/env bash
# The browser tests (#695) against the compose stack, for .github/workflows/browser-tests.yml (#764): start the stack,
# build the test project, install Chromium, run the flows with FITLIFE_BROWSER_TESTS=1, and stop the stack with
# `docker compose down -v` on every way out. A failed run is tried once more, here only: a local
# `FITLIFE_BROWSER_TESTS=1 dotnet test tests/MemberPortal.Browser.Tests -c Release` never retries.
# A failing flow leaves its trace.zip and a screenshot in TestResults/<test>/ (the workflow uploads them).
# Usage: tools/ci/browser-tests.sh   (run from the repo root; exit code 0 = the flows pass)
# Needs docker, dotnet and pwsh on PATH. Tests: tools/ci/browser-tests-workflow.test.sh
set -uo pipefail

compose_dir=${BROWSER_TESTS_COMPOSE_DIR:-deploy/compose} # the test points it at a copy
project=tests/MemberPortal.Browser.Tests
results=$PWD/TestResults

stop_stack() { (cd "$compose_dir" && docker compose down -v); }

# The made-up passwords in .env.example are what CI uses, and the flows' defaults (deploy/compose/README.md).
# A local .env is kept. The flows log in once or twice each, and a retry runs them again: a run makes more log-ins
# than .env.example's burst (10) covers before the minute refills, so the later flows would get 429 (#964). The
# .env CI creates gets a higher burst, as api-tests.sh gives its collections (#556); a person's .env is kept as it is.
ci_login_burst=40
if [ ! -f "$compose_dir/.env" ]; then
  grep -v '^LOGIN_RATE_BURST=' "$compose_dir/.env.example" > "$compose_dir/.env"
  printf '\nLOGIN_RATE_BURST=%s\n' "$ci_login_burst" >> "$compose_dir/.env"
fi

trap stop_stack EXIT
echo "::group::Start the stack"
if ! (cd "$compose_dir" && docker compose up -d --wait); then
  echo "::endgroup::"
  echo "::error::browser-tests: the compose stack in $compose_dir didn't start, so no flow ran."
  exit 1
fi
echo "::endgroup::"

echo "::group::Build the browser tests and install Chromium"
if ! dotnet build "$project" -c Release -v q; then
  echo "::endgroup::"
  echo "::error::browser-tests: $project didn't build."
  exit 1
fi
# VERIFY #1380: print the commands --with-deps would run, then time the real one.
pwsh "$project/bin/Release/net10.0/playwright.ps1" install-deps --dry-run chromium || echo "VERIFY #1380: install-deps --dry-run failed with exit $?"
start_seconds=$SECONDS
if ! pwsh "$project/bin/Release/net10.0/playwright.ps1" install --with-deps chromium; then
  echo "::endgroup::"
  echo "::error::browser-tests: Chromium couldn't be installed."
  exit 1
fi
echo "VERIFY #1380: install --with-deps took $((SECONDS - start_seconds)) s"
echo "::endgroup::"

run_flows() {
  FITLIFE_BROWSER_TESTS=1 dotnet test "$project" -c Release --no-build -v q --logger "console;verbosity=normal" \
    -- NUnit.WorkDirectory="$results"
}

if run_flows; then
  exit 0
fi
echo "::warning::browser-tests: a flow failed; trying once more (CI only, #764)."
if run_flows; then
  exit 0
fi
echo "::error::browser-tests: a flow failed twice. The trace.zip and screenshot are in the browser-test-results artifact."
exit 1
