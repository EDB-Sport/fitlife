#!/usr/bin/env bash
# API, integration, end-to-end and mock-server tests with Newman (issue #22, docs/METHODOLOGY.md section 7,
# docs/TECHNICAL_REFERENCE.md section 6 and section 10, api-tests.yml).
# Starts the compose stack from deploy/compose/, runs every collection with environments/ci (the mock tests
# against the local mock server, then once more against the public Postman Mock Server) and the
# cli, junit and htmlextra reporters, and stops the stack again. One failing collection doesn't stop
# the others, but it fails the run. Reports go to newman-reports/.
# Prints the seconds of the stack start and of every collection, and the whole run's total (from the top of
# this script until the stack is stopped), and fails the run when the total goes over its time budget (#703, #809).
# After the collections it stops the rabbitmq container: NotificationService, which consumes from it, must answer
# /health 503 and /health/live 200 through the gateway, and /health 200 again once rabbitmq is started (#698). It
# runs last, so it can't disturb a collection, and each wait gives up after 60 s.
# Needs docker, curl and newman (with newman-reporter-htmlextra) on PATH.
# Usage: tools/ci/api-tests.sh   (run from the repo root; exit code 0 = every collection passes)
#        API_TESTS_BUILD=1 tools/ci/api-tests.sh   rebuilds the fitlife/*:local images first (`up --build`).
#        Off by default: compose then reuses the images it has, which may be older than your change (#284).
#        API_TESTS_BUDGET_SECONDS=900 tools/ci/api-tests.sh   replaces the time budget. Building and pulling
#        images count against it, so a local run that does either may need a higher one.
#        API_TESTS_OUTAGE_WAIT_SECONDS=120 tools/ci/api-tests.sh   replaces the 60 s of each wait of the outage step.
#        API_TESTS_CLOCK=<command> tools/ci/api-tests.sh   replaces the clock the run's seconds are measured with, for
#        the tests: the command prints the seconds, and a fake clock moves on where the stubs would sleep (#989).
set -uo pipefail
shopt -s nullglob

# The time in whole seconds. SECONDS follows the wall clock, which can step backwards while the run is going
# (WSL2 syncs its clock with Windows); a measured total could then come out negative and slip under its budget,
# which made a timing case of the tests pass at random (#989). The tests set API_TESTS_CLOCK to a fake clock.
now() {
  if [ -n "${API_TESTS_CLOCK:-}" ]; then "$API_TESTS_CLOCK"; else echo "$SECONDS"; fi
}

run_started=$(now)

compose_dir=deploy/compose
postman=tests/postman
environment=$postman/environments/ci.postman_environment.json
reports=newman-reports

# The whole run's time budget in seconds, stack start and stop included (#703, #809): 6 minutes. The CI step
# took 152-213 s in 11 runs on 2026-11-30, most of it the stack start (178 of 194 s in run 46430628269).
# One named value; API_TESTS_BUDGET_SECONDS overrides it.
budget_seconds=${API_TESTS_BUDGET_SECONDS:-360}

# Collections in the order they run. mocks/*.mock.postman_collection.json backs the mock server and isn't a test.
collections=(
  "$postman"/services/*.postman_collection.json
  "$postman"/integration/*.postman_collection.json
  "$postman"/e2e/*.postman_collection.json
  "$postman"/mocks/*.mock-tests.postman_collection.json
)

stop_stack() { (cd "$compose_dir" && docker compose down -v); }

# NotificationService through the gateway: ports.sh moves the gateway's port.
notification=http://localhost:${GATEWAY_PORT:-8080}/api/notification
outage_wait=${API_TESTS_OUTAGE_WAIT_SECONDS:-60}

# expect_status <url> <status>: asks until the url answers that status; false after $outage_wait seconds.
# The wait is real time (SECONDS), not the run's clock: API_TESTS_CLOCK fakes how long the run took, and a fake
# clock would never reach the end of the wait.
expect_status() {
  local until=$((SECONDS + outage_wait)) got
  while :; do
    got=$(curl --silent --output /dev/null --max-time 10 --write-out '%{http_code}' "$1")
    [ "$got" = "$2" ] && return 0
    [ "$SECONDS" -ge "$until" ] && break
    sleep 1
  done
  echo "::error::api-tests: $1 answered $got, not $2, for ${outage_wait} s."
  return 1
}

start_rabbitmq() { (cd "$compose_dir" && docker compose start rabbitmq); }

# The RabbitMQ outage (#698). rabbitmq is started again whatever the checks say, also when the run is interrupted.
rabbitmq_outage() {
  local result=0
  trap 'start_rabbitmq; stop_stack' EXIT
  if (cd "$compose_dir" && docker compose stop rabbitmq); then
    expect_status "$notification/health" 503 && expect_status "$notification/health/live" 200 || result=1
  else
    echo "::error::api-tests: rabbitmq couldn't be stopped."
    result=1
  fi
  if ! start_rabbitmq || ! expect_status "$notification/health" 200; then result=1; fi
  trap stop_stack EXIT
  return "$result"
}

# The made-up passwords in .env.example are what CI uses (deploy/compose/README.md). A local .env is kept.
# Every collection logs in, and one run makes more log-ins than .env.example's burst (10) allows: the collection
# after the limit would get 429 (#556). So the .env CI creates gets a higher burst; production keeps .env.example's.
ci_login_burst=30
if [ ! -f "$compose_dir/.env" ]; then
  grep -v '^LOGIN_RATE_BURST=' "$compose_dir/.env.example" > "$compose_dir/.env"
  printf '\nLOGIN_RATE_BURST=%s\n' "$ci_login_burst" >> "$compose_dir/.env"
fi

up=(docker compose up -d --wait)
[ "${API_TESTS_BUILD:-0}" = 1 ] && up+=(--build)

trap stop_stack EXIT
echo "::group::Start the stack"
stack_started=$(now)
if ! (cd "$compose_dir" && "${up[@]}"); then
  echo "::endgroup::"
  echo "::error::api-tests: the compose stack in $compose_dir didn't start, so no collection ran."
  exit 1
fi
timing_names=("stack start")
timing_seconds=("$(( $(now) - stack_started ))")
echo "::endgroup::"

mkdir -p "$reports"
failed=0
for collection in "${collections[@]}"; do
  folder=$(basename "$(dirname "$collection")")
  name="$folder-$(basename "$collection" .postman_collection.json)"
  echo "::group::$collection"
  started=$(now)
  if ! newman run "$collection" -e "$environment" -r cli,junit,htmlextra \
      --reporter-junit-export "$reports/$name.xml" \
      --reporter-htmlextra-export "$reports/$name.html"; then
    echo "::error::api-tests: $collection failed."
    failed=1
  fi
  elapsed=$(( $(now) - started ))
  timing_names+=("$name")
  timing_seconds+=("$elapsed")
  echo "::endgroup::"
done

# The mock tests once more against the public Postman Mock Server (environments/local), whose report is the
# evidence the project needs (#279). Postman's cloud is outside this repo, so a failure here only warns.
for collection in "$postman"/mocks/*.mock-tests.postman_collection.json; do
  name="mocks-public-$(basename "$collection" .postman_collection.json)"
  echo "::group::$collection (public Postman Mock Server)"
  started=$(now)
  if ! newman run "$collection" -e "$postman/environments/local.postman_environment.json" -r cli,junit,htmlextra \
      --reporter-junit-export "$reports/$name.xml" \
      --reporter-htmlextra-export "$reports/$name.html"; then
    echo "::warning::api-tests: $collection failed against the public Postman Mock Server; the local mock run decides the job."
  fi
  elapsed=$(( $(now) - started ))
  timing_names+=("$name")
  timing_seconds+=("$elapsed")
  echo "::endgroup::"
done

echo "::group::RabbitMQ outage"
started=$(now)
rabbitmq_outage || failed=1
timing_names+=("rabbitmq outage")
timing_seconds+=("$(( $(now) - started ))")
echo "::endgroup::"

# Stopped here and not only on exit, so the total includes it.
stop_stack
trap - EXIT
total_seconds=$(( $(now) - run_started ))

# The seconds of each step and the whole run's total, on stdout and on the run's summary page (#703, #809).
echo "Timing (seconds per step):"
for i in "${!timing_names[@]}"; do
  echo "  ${timing_names[$i]}: ${timing_seconds[$i]}s"
done
echo "  total: ${total_seconds}s of the ${budget_seconds}s budget"
if [ -n "${GITHUB_STEP_SUMMARY:-}" ]; then
  {
    echo "### api-tests: seconds per step"
    echo
    echo "| Step | Seconds |"
    echo "|---|---|"
    for i in "${!timing_names[@]}"; do
      echo "| ${timing_names[$i]} | ${timing_seconds[$i]} |"
    done
    echo "| **Total** | **${total_seconds}** |"
    echo
    echo "The budget is ${budget_seconds}s."
  } >> "$GITHUB_STEP_SUMMARY"
fi

if [ "$total_seconds" -gt "$budget_seconds" ]; then
  echo "::error::api-tests: the run took ${total_seconds}s in total, over the ${budget_seconds}s budget."
  failed=1
fi
if [ "$failed" -eq 0 ]; then echo "Every collection passed (${#collections[@]} run)."; fi
exit "$failed"
