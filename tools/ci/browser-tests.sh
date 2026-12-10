#!/usr/bin/env bash
# The browser tests (#695) against the compose stack, for .github/workflows/browser-tests.yml (#764): start the stack,
# build the test project, install Chromium and its system packages (their .debs come from the workflow's apt archive
# cache, #1380), run the flows with FITLIFE_BROWSER_TESTS=1, and stop the stack with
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

# TEMP #1380: a dispatch run that only fills the apt cache, so the next run can show a cache hit.
if [ "${BROWSER_TESTS_CACHE_ONLY:-}" = 1 ]; then
  if ! dotnet build "$project" -c Release -v q; then exit 1; fi
  pwsh "$project/bin/Release/net10.0/playwright.ps1" install-deps chromium || exit 1
  exit 0
fi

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
# The two halves of `install --with-deps`, which the Playwright docs say installs the browser and its OS
# dependencies (#1380). The .debs of the system packages come from the apt archive cache the workflow restores,
# so a slow mirror can't eat the job's time; Chromium comes from its own cache. Split, a failure names its half.
if ! pwsh "$project/bin/Release/net10.0/playwright.ps1" install-deps chromium; then
  echo "::endgroup::"
  echo "::error::browser-tests: Chromium's system packages couldn't be installed."
  exit 1
fi
if ! pwsh "$project/bin/Release/net10.0/playwright.ps1" install chromium; then
  echo "::endgroup::"
  echo "::error::browser-tests: Chromium couldn't be installed."
  exit 1
fi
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
