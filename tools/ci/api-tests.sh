#!/usr/bin/env bash
# API, integration, end-to-end and mock-server tests with Newman (issue #22, docs/METHODOLOGY.md section 7,
# docs/TECHNICAL_REFERENCE.md section 6 and section 10, api-tests.yml).
# Starts the compose stack from deploy/compose/, runs every collection with environments/ci (the mock tests
# against the local mock server, then once more against the public Postman Mock Server) and the
# cli, junit and htmlextra reporters, and stops the stack again. One failing collection doesn't stop
# the others, but it fails the run. Reports go to newman-reports/.
# It starts the stack with the compose profile full, whatever the age of the local deploy/compose/.env: one made
# before #1009 has no COMPOSE_PROFILES, and a plain up would start the light stack, without the mock-server that the
# mock-tests and payment collections need (#1087).
# Prints the seconds of the stack start and of every collection, and the whole run's total (from the top of
# this script until the stack is stopped), and fails the run when the total goes over its time budget (#703, #809).
# After the collections it stops the rabbitmq container: NotificationService, which consumes from it, must answer
# /health 503 and /health/live 200 through the gateway, and /health 200 again once rabbitmq is started (#698).
# While it is stopped the demo Medlem reserves a seat, and once it is started the Medlem's notification log has the
# ReservationMade: Booking kept the event with the class session until RabbitMQ took it (#980). Also while it is
# stopped the Medlem pauses all of next month (#1108), which answers 200, and once it is started the notification log
# has the MembershipPaused: Membership kept it with the membership until RabbitMQ took it (#1032). Then the pause is ended.
# Then it stops membership-svc, which proves TO-BE-kontekst §5 "Robust" (a failure in one service doesn't stop
# booking): through the gateway the class schedule and Booking's /health still answer 200 and reserving answers 503
# MembershipUnavailable, and once membership-svc is started the same reservation answers 201 (#979). That step
# reserves in the class session before the RabbitMQ step's, because a member can't hold two seats in one.
# Both outage steps run after the collections, so they can't disturb one, and each wait gives up after 60 s.
# Last, the MongoDB backup and restore (#1150): tools/ops/mongodb-backup.sh backs the stack up, the booking database is
# dropped, tools/ops/mongodb-restore.sh restores it, and the demo Medlem's reservation from the Membership step is there
# again. It prints the milliseconds the restore took (the RTO of a lost database). It runs only on this CI stack.
# Needs docker, curl, jq and newman (with newman-reporter-htmlextra) on PATH.
# Usage: tools/ci/api-tests.sh   (run from the repo root; exit code 0 = every collection passes)
#        API_TESTS_BUILD=1 tools/ci/api-tests.sh   rebuilds the fitlife/*:local images first (`up --build`).
#        Off by default: compose then reuses the images it has, which may be older than your change (#284).
#        API_TESTS_BUDGET_SECONDS=900 tools/ci/api-tests.sh   replaces the time budget. Building and pulling
#        images count against it, so a local run that does either may need a higher one.
#        API_TESTS_OUTAGE_WAIT_SECONDS=120 tools/ci/api-tests.sh   replaces the 60 s of each wait of the outage steps.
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

# The time in milliseconds, for a step that takes less than a second (the MongoDB restore). Bash 5's EPOCHREALTIME
# (CI); an older bash (macOS) falls back to whole seconds. The fake clock of the tests counts seconds.
now_ms() {
  if [ -z "${API_TESTS_CLOCK:-}" ] && [ -n "${EPOCHREALTIME:-}" ]; then
    local t=${EPOCHREALTIME/[.,]/}
    echo $((t / 1000))
  else
    echo $(($(now) * 1000))
  fi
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

# How long Booking may take to answer 503 MembershipUnavailable with Membership stopped (#991): Booking's own limit
# is 2 s (Membership:Resilience in appsettings.json, TO-BE section 5), plus CI margin. Whole seconds, like the clock.
membership_unavailable_max_seconds=5

# Collections in the order they run. mocks/*.mock.postman_collection.json backs the mock server and isn't a test.
collections=(
  "$postman"/services/*.postman_collection.json
  "$postman"/integration/*.postman_collection.json
  "$postman"/e2e/*.postman_collection.json
  "$postman"/mocks/*.mock-tests.postman_collection.json
)

# The full stack whatever the age of the local .env (#1087): a .env made before #1009 has no COMPOSE_PROFILES,
# and a plain up would start the light stack, without loki, grafana and mock-server. --profile full, as
# tools/dev/preview.sh <pr> --full passes it, starts every container.
compose() { (cd "$compose_dir" && docker compose --profile full "$@"); }

stop_stack() { compose down -v; }

# The services through the gateway: ports.sh moves the gateway's port.
gateway=http://localhost:${GATEWAY_PORT:-8080}
notification=$gateway/api/notification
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

start_rabbitmq() { compose start rabbitmq; }
start_membership() { compose start membership-svc; }

# The seconds one request may take. Booking's resilience handler gives up on Membership after 30 s in all (the
# defaults of AddStandardResilienceHandler, MembershipClientRegistration), so a reservation that takes longer than
# that and a margin gets no answer here (status 000) and fails the Membership step.
request_limit=35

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

# free_class_session <n>: prints the id of a class session with a free seat, days ahead and inside the 4 weeks one can
# book: the one n places after the middle of the demo schedule's free ones (n may be negative). The two outage steps take different ones, because a member
# can't hold two seats in one class session. False, with an error line, when there is none.
free_class_session() {
  local id
  ask "$gateway/api/booking/class-sessions"
  id=$(jq -r --argjson n "$1" '[.[] | select((.isCancelled | not) and .freeSeats > 0)] | .[[(length / 2 | floor) + $n, 0] | max].id // empty' <<<"$answer" 2>/dev/null)
  if [ -z "$id" ]; then
    echo "::error::api-tests: the class schedule has no class session with a free seat to reserve in; it answered $status." >&2
    return 1
  fi
  echo "$id"
}

# log_in <e-mail key> <password key>: prints the demo account's access token; false if the log-in fails. It runs
# inside $( ), so its error line goes to stderr, or the capture would swallow it. notices too.
log_in() {
  ask -X POST -H 'Content-Type: application/json' \
    --data "$(jq -n --arg email "$(demo "$1")" --arg password "$(demo "$2")" '{$email, $password}')" "$gateway/api/identity/tokens"
  [ "$status" = 200 ] || { unexpected "the log-in of $1" >&2; return 1; }
  jq -r '.accessToken' <<<"$answer"
}

# notices <admin token> <member id> <kind>: prints how many notifications of that kind the member has got
notices() {
  ask -H "Authorization: Bearer $1" "$notification/notifications?memberId=$2"
  [ "$status" = 200 ] || { unexpected "the notification log" >&2; return 1; }
  jq --arg kind "$3" '[.[] | select(.kind == $kind)] | length' <<<"$answer"
}

# The RabbitMQ outage (#698, #980, #1032). The demo Medlem logs in and joins, and an Admin logs in, while RabbitMQ is up.
# rabbitmq is started again whatever the checks say, also when the run is interrupted.
rabbitmq_outage() {
  local result=0 medlem admin class_session member before='' now until paused=0 pause pauses_before=''
  # The pause below is from the Danish date (#1295). Without time zone data, date falls back to UTC without a word
  case "$(TZ=Europe/Copenhagen date +%Z)" in
    CET | CEST) ;;
    *) echo "::error::api-tests: no time zone data for Europe/Copenhagen (install tzdata)."; return 1 ;;
  esac
  medlem=$(log_in medlemEmail medlemPassword) || return 1
  admin=$(log_in adminEmail adminPassword) || return 1
  # Joining gives the Medlem an active membership; the Medlem may have one already
  ask -X POST -H "Authorization: Bearer $medlem" "$gateway/api/membership/members"
  if [ "$status" != 201 ] && [ "$status" != 409 ]; then unexpected joining; return 1; fi
  class_session=$(free_class_session 0) || return 1

  trap 'start_rabbitmq; stop_stack' EXIT
  if compose stop rabbitmq; then
    expect_status "$notification/health" 503 && expect_status "$notification/health/live" 200 || result=1
    ask -X POST -H "Authorization: Bearer $medlem" "$gateway/api/booking/class-sessions/$class_session/reservations"
    if [ "$status" = 201 ]; then
      member=$(jq -r '.memberId' <<<"$answer")
      before=$(notices "$admin" "$member" ReservationMade) || before=''
      pauses_before=$(notices "$admin" "$member" MembershipPaused) || pauses_before=''
    else
      unexpected "reserving with rabbitmq stopped"
      result=1
    fi
    # All of next month, counted from Membership's today, the Danish date (#1295): a pause covers whole months, from
    # next month at the earliest (#1108). Between Danish and UTC midnight on the last day of a month, the UTC month would
    # already be "this month" in Denmark, and the pause PauseStartsThisMonth. jq adds the months: BSD date has no -d.
    pause=$(jq -nc --arg today "$(TZ=Europe/Copenhagen date +%F)" '($today + "T00:00:00Z" | fromdate | gmtime) as $t
      | ([$t[0], $t[1] + 1, 1, 0, 0, 0, 0, 0] | mktime) as $from
      | {from: ($from | strftime("%Y-%m-%d")), to: (([$t[0], $t[1] + 2, 1, 0, 0, 0, 0, 0] | mktime) - 86400 | strftime("%Y-%m-%d"))}')
    ask -X PUT -H "Authorization: Bearer $medlem" -H 'Content-Type: application/json' --data "$pause" "$gateway/api/membership/members/me/pause"
    if [ "$status" = 200 ]; then paused=1; else unexpected "pausing with rabbitmq stopped"; result=1; fi
  else
    echo "::error::api-tests: rabbitmq couldn't be stopped."
    result=1
  fi
  if ! start_rabbitmq || ! expect_status "$notification/health" 200; then result=1; fi

  # Booking publishes the kept event once RabbitMQ is back, and Notification logs it
  if [ -n "$before" ]; then
    until=$((SECONDS + outage_wait))
    while now=$(notices "$admin" "$member" ReservationMade) && [ "$now" -le "$before" ] && [ "$SECONDS" -lt "$until" ]; do sleep 1; done
    if [ -z "$now" ] || [ "$now" -le "$before" ]; then
      echo "::error::api-tests: the Medlem's notification log has no new ReservationMade ${outage_wait} s after rabbitmq started; Booking lost the event."
      result=1
    fi
  else
    result=1
  fi

  # Membership publishes the kept MembershipPaused once RabbitMQ is back, and Notification logs it. A pause starts next
  # month at the earliest (#1108), and until about the 4th of a month the 28 days one can book end before it, so no seat
  # inside it can be reserved then; the step checks the notice, which every run has, instead of Booking freeing a seat
  if [ "$paused" = 1 ] && [ -n "$pauses_before" ]; then
    until=$((SECONDS + outage_wait))
    while now=$(notices "$admin" "$member" MembershipPaused) && [ "$now" -le "$pauses_before" ] && [ "$SECONDS" -lt "$until" ]; do sleep 1; done
    if [ -z "$now" ] || [ "$now" -le "$pauses_before" ]; then
      echo "::error::api-tests: the Medlem's notification log has no new MembershipPaused ${outage_wait} s after rabbitmq started; Membership lost MembershipPaused."
      result=1
    fi
  fi
  # Ended whatever the check says, so the Membership step can reserve
  if [ "$paused" = 1 ]; then
    ask -X DELETE -H "Authorization: Bearer $medlem" "$gateway/api/membership/members/me/pause"
    [ "$status" = 200 ] || { unexpected "ending the pause"; result=1; }
  fi
  trap stop_stack EXIT
  return "$result"
}

# The Membership outage (#979). The demo Medlem logs in and joins while Membership is up; every check runs, and
# membership-svc is started again whatever they say, also when the run is interrupted.
membership_outage() {
  local result=0 token class_session reservation started took
  token=$(log_in medlemEmail medlemPassword) || return 1

  # Joining gives the Medlem an active membership; the Medlem may have one already
  ask -X POST -H "Authorization: Bearer $token" "$gateway/api/membership/members"
  if [ "$status" != 201 ] && { [ "$status" != 409 ] || [ "$(problem_code)" != AccountIsAlreadyAMember ]; }; then
    unexpected joining
    return 1
  fi

  class_session=$(free_class_session -1) || return 1
  reservation=$gateway/api/booking/class-sessions/$class_session/reservations

  trap 'start_membership; stop_stack' EXIT
  if compose stop membership-svc; then
    ask "$gateway/api/booking/class-sessions"
    [ "$status" = 200 ] || { unexpected "the class schedule with Membership stopped"; result=1; }

    started=$(now)
    ask -X POST -H "Authorization: Bearer $token" "$reservation"
    if [ "$status" = 503 ] && [ "$(problem_code)" = MembershipUnavailable ]; then
      took=$(($(now) - started))
      echo "With Membership stopped, reserving answered 503 MembershipUnavailable after ${took} s."
      if [ "$took" -gt "$membership_unavailable_max_seconds" ]; then
        echo "::error::api-tests: reserving with Membership stopped answered 503 after ${took} s, over the ${membership_unavailable_max_seconds} s limit."
        result=1
      fi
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

# The MongoDB backup and restore (#1150). The demo Medlem's reservation from the Membership step is the data that must
# come back. The archive goes to a temporary folder, never into the repo.
ops=$(cd "$(dirname "${BASH_SOURCE[0]}")/../ops" && pwd)
backup_and_restore() {
  local token class_session folder started took
  token=$(log_in medlemEmail medlemPassword) || return 1
  ask -H "Authorization: Bearer $token" "$gateway/api/booking/reservations/mine"
  class_session=$(jq -r '.reservations[0].classSessionId // empty' <<<"$answer" 2>/dev/null)
  if [ "$status" != 200 ] || [ -z "$class_session" ]; then unexpected "the Medlem's reservations before the backup"; return 1; fi

  folder=$(mktemp -d)
  "$ops/mongodb-backup.sh" "$folder/mongodb.archive.gz" || { rm -rf "$folder"; return 1; }
  # mongosh logs in from inside its script, with the root user from the container's environment (process.env), so the
  # password is never an argument
  if ! (cd "$compose_dir" && docker compose exec -T mongodb mongosh --quiet --nodb --eval \
      'const admin = connect("mongodb://localhost:27017/admin"); admin.auth(process.env.MONGO_INITDB_ROOT_USERNAME, process.env.MONGO_INITDB_ROOT_PASSWORD); admin.getSiblingDB("booking").dropDatabase()'); then
    echo "::error::api-tests: the booking database couldn't be dropped."
    rm -rf "$folder"
    return 1
  fi

  started=$(now_ms)
  "$ops/mongodb-restore.sh" --yes "$folder/mongodb.archive.gz" || { rm -rf "$folder"; return 1; }
  took=$(($(now_ms) - started))
  rm -rf "$folder"
  echo "The MongoDB restore took ${took} ms."

  ask -H "Authorization: Bearer $token" "$gateway/api/booking/reservations/mine"
  if [ "$status" != 200 ] || ! jq -e --arg id "$class_session" 'any(.reservations[]; .classSessionId == $id)' <<<"$answer" >/dev/null 2>&1; then
    echo "::error::api-tests: the reservation on $class_session is not there after the restore; it answered $status $answer"
    return 1
  fi
}

# The made-up passwords in .env.example are what CI uses (deploy/compose/README.md). A local .env is kept.
# Every collection logs in, and one run makes more log-ins than .env.example's burst (10) allows: the collection
# after the limit would get 429 (#556). So the .env CI creates gets a higher burst; production keeps .env.example's.
# The collections make 33 requests in the log-in zone (log-ins, and password changes, #1195), the two outage steps 3 more and
# the backup step 1 (tools/ci/api-tests.test.sh checks the sum).
ci_login_burst=40
if [ ! -f "$compose_dir/.env" ]; then
  grep -v '^LOGIN_RATE_BURST=' "$compose_dir/.env.example" > "$compose_dir/.env"
  printf '\nLOGIN_RATE_BURST=%s\n' "$ci_login_burst" >> "$compose_dir/.env"
fi

up=(up -d --wait)
[ "${API_TESTS_BUILD:-0}" = 1 ] && up+=(--build)

trap stop_stack EXIT
echo "::group::Start the stack"
stack_started=$(now)
if ! compose "${up[@]}"; then
  echo "::endgroup::"
  echo "::error::api-tests: the compose stack in $compose_dir didn't start, so no collection ran."
  exit 1
fi
timing_names=("stack start")
timing_seconds=("$(( $(now) - stack_started ))")
echo "::endgroup::"

mkdir -p "$reports"
failed=0

# The mock-tests and the payment collections reach the mock server on its host port; it is part of the full stack,
# so when it isn't running they fail with connection errors. Name the cause (#1087).
if ! compose ps --status running --services | grep -qx mock-server; then
  echo "::error::api-tests: the mock-server isn't running: the mock-tests and the payment collections need it, and it is in the compose profile full (deploy/compose/README.md, \"Light stack and full stack\")."
  failed=1
fi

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

echo "::group::Membership outage"
started=$(now)
membership_outage || failed=1
timing_names+=("membership outage")
timing_seconds+=("$(( $(now) - started ))")
echo "::endgroup::"

echo "::group::MongoDB backup and restore"
started=$(now)
backup_and_restore || failed=1
timing_names+=("mongodb backup and restore")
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
