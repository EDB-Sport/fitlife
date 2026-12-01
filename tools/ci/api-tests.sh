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
# /health 503 and /health/live 200 through the gateway, and /health 200 again once rabbitmq is started (#698).
# Then it stops membership-svc, which proves TO-BE-kontekst §5 "Robust" (a failure in one service doesn't stop
# booking): through the gateway the class schedule and Booking's /health still answer 200 and reserving answers 503
# MembershipUnavailable, and once membership-svc is started the same reservation answers 201 (#979).
# Both outage steps run after the collections, so they can't disturb one, and each wait gives up after 60 s.
# Needs docker, curl, jq and newman (with newman-reporter-htmlextra) on PATH.
# Usage: tools/ci/api-tests.sh   (run from the repo root; exit code 0 = every collection passes)
#        API_TESTS_BUILD=1 tools/ci/api-tests.sh   rebuilds the fitlife/*:local images first (`up --build`).
#        Off by default: compose then reuses the images it has, which may be older than your change (#284).
#        API_TESTS_BUDGET_SECONDS=900 tools/ci/api-tests.sh   replaces the time budget. Building and pulling
#        images count against it, so a local run that does either may need a higher one.
#        API_TESTS_OUTAGE_WAIT_SECONDS=120 tools/ci/api-tests.sh   replaces the 60 s of each wait of the outage steps.
set -uo pipefail
shopt -s nullglob
run_started=$SECONDS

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

# The services through the gateway: ports.sh moves the gateway's port.
gateway=http://localhost:${GATEWAY_PORT:-8080}
notification=$gateway/api/notification
outage_wait=${API_TESTS_OUTAGE_WAIT_SECONDS:-60}

# expect_status <url> <status>: asks until the url answers that status; false after $outage_wait seconds.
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

# The seconds one request of the Membership step may take. Booking's resilience handler gives up on Membership after
# 30 s in all (the defaults of AddStandardResilienceHandler, MembershipClientRegistration), so a reservation that
# takes longer than that and a margin gets no answer here (status 000) and fails the step.
request_limit=35

start_membership() { (cd "$compose_dir" && docker compose start membership-svc); }

# ask <curl arguments, the url last>: one request. Sets $status and $answer, the body.
ask() {
  local response
  response=$(curl --silent --max-time "$request_limit" --write-out '\n%{http_code}' "$@")
  status=${response##*$'\n'}
  answer=${response%$'\n'*}
}

# unexpected <what was asked>: the error line, with what answered
unexpected() { echo "::error::api-tests: $1 answered $status $answer"; }

problem_code() { jq -r '.code // empty' <<<"$answer" 2>/dev/null; }

demo() { jq -r --arg key "$1" '.values[] | select(.key == $key).value' "$environment"; }

# The Membership outage (#979). The demo Medlem logs in and joins while Membership is up; every check runs, and
# membership-svc is started again whatever they say, also when the run is interrupted.
membership_outage() {
  local result=0 token class_session reservation credentials started
  credentials=$(jq -n --arg email "$(demo medlemEmail)" --arg password "$(demo medlemPassword)" '{$email, $password}')
  ask -X POST -H 'Content-Type: application/json' --data "$credentials" "$gateway/api/identity/tokens"
  [ "$status" = 200 ] || { unexpected "the demo Medlem's log-in"; return 1; }
  token=$(jq -r '.accessToken' <<<"$answer")

  # Joining gives the Medlem an active membership; the Medlem may have one already
  ask -X POST -H "Authorization: Bearer $token" "$gateway/api/membership/members"
  if [ "$status" != 201 ] && { [ "$status" != 409 ] || [ "$(problem_code)" != AccountIsAlreadyAMember ]; }; then
    unexpected joining
    return 1
  fi

  # A class session in the middle of the demo schedule: days ahead, and inside the 4 weeks one can book
  ask "$gateway/api/booking/class-sessions"
  class_session=$(jq -r '[.[] | select((.isCancelled | not) and .freeSeats > 0)] | .[length / 2 | floor].id // empty' <<<"$answer" 2>/dev/null)
  if [ -z "$class_session" ]; then
    echo "::error::api-tests: the class schedule has no class session with a free seat; it answered $status."
    return 1
  fi
  reservation=$gateway/api/booking/class-sessions/$class_session/reservations

  trap 'start_membership; stop_stack' EXIT
  if (cd "$compose_dir" && docker compose stop membership-svc); then
    ask "$gateway/api/booking/class-sessions"
    [ "$status" = 200 ] || { unexpected "the class schedule with Membership stopped"; result=1; }

    started=$SECONDS
    ask -X POST -H "Authorization: Bearer $token" "$reservation"
    if [ "$status" = 503 ] && [ "$(problem_code)" = MembershipUnavailable ]; then
      echo "With Membership stopped, reserving answered 503 MembershipUnavailable after $((SECONDS - started)) s."
    else
      unexpected "reserving with Membership stopped"
      result=1
    fi

    ask "$gateway/api/booking/health"
    [ "$status" = 200 ] || { unexpected "Booking's /health with Membership stopped"; result=1; }
  else
    echo "::error::api-tests: membership-svc couldn't be stopped."
    result=1
  fi

  if start_membership && expect_status "$gateway/api/membership/health" 200; then
    ask -X POST -H "Authorization: Bearer $token" "$reservation"
    [ "$status" = 201 ] || { unexpected "reserving after Membership started"; result=1; }
  else
    result=1
  fi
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
stack_started=$SECONDS
if ! (cd "$compose_dir" && "${up[@]}"); then
  echo "::endgroup::"
  echo "::error::api-tests: the compose stack in $compose_dir didn't start, so no collection ran."
  exit 1
fi
timing_names=("stack start")
timing_seconds=("$((SECONDS - stack_started))")
echo "::endgroup::"

mkdir -p "$reports"
failed=0
for collection in "${collections[@]}"; do
  folder=$(basename "$(dirname "$collection")")
  name="$folder-$(basename "$collection" .postman_collection.json)"
  echo "::group::$collection"
  started=$SECONDS
  if ! newman run "$collection" -e "$environment" -r cli,junit,htmlextra \
      --reporter-junit-export "$reports/$name.xml" \
      --reporter-htmlextra-export "$reports/$name.html"; then
    echo "::error::api-tests: $collection failed."
    failed=1
  fi
  elapsed=$((SECONDS - started))
  timing_names+=("$name")
  timing_seconds+=("$elapsed")
  echo "::endgroup::"
done

# The mock tests once more against the public Postman Mock Server (environments/local), whose report is the
# evidence the project needs (#279). Postman's cloud is outside this repo, so a failure here only warns.
for collection in "$postman"/mocks/*.mock-tests.postman_collection.json; do
  name="mocks-public-$(basename "$collection" .postman_collection.json)"
  echo "::group::$collection (public Postman Mock Server)"
  started=$SECONDS
  if ! newman run "$collection" -e "$postman/environments/local.postman_environment.json" -r cli,junit,htmlextra \
      --reporter-junit-export "$reports/$name.xml" \
      --reporter-htmlextra-export "$reports/$name.html"; then
    echo "::warning::api-tests: $collection failed against the public Postman Mock Server; the local mock run decides the job."
  fi
  elapsed=$((SECONDS - started))
  timing_names+=("$name")
  timing_seconds+=("$elapsed")
  echo "::endgroup::"
done

echo "::group::RabbitMQ outage"
started=$SECONDS
rabbitmq_outage || failed=1
timing_names+=("rabbitmq outage")
timing_seconds+=("$((SECONDS - started))")
echo "::endgroup::"

echo "::group::Membership outage"
started=$SECONDS
membership_outage || failed=1
timing_names+=("membership outage")
timing_seconds+=("$((SECONDS - started))")
echo "::endgroup::"

# Stopped here and not only on exit, so the total includes it.
stop_stack
trap - EXIT
total_seconds=$((SECONDS - run_started))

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
