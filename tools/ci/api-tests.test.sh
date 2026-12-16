#!/usr/bin/env bash
# Tests for tools/ci/api-tests.sh (issue #22). Each case runs the script in a fixture repo with stub
# `docker` and `newman` commands that log their arguments, so no Docker or Node is needed.
# Usage: tools/ci/api-tests.test.sh   (exit code 0 = every case passes)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

here=$(cd "$(dirname "$0")" && pwd)
script="$here/api-tests.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
failures=0
# A developer who exports API_TESTS_BUILD or API_TESTS_CLOCK must not change the cases that run without it.
unset API_TESTS_BUILD API_TESTS_CLOCK

# Stubs: each call is one line in $work/calls. newman fails for a collection named *failing*, `docker compose up`
# fails when STUB_UP_FAILS=1, and the timing cases (#703, #809) use a fake clock: API_TESTS_CLOCK points the script
# at $work/bin/clock, which prints the seconds in $CALLS.clock, and a slow newman moves it on by 1 s and a slow
# `docker compose <command>` by 2 s. Nothing sleeps, so neither load nor the wall clock, which can step backwards
# and once made a 2 s stop measure -1 s and stay under its 1 s budget (#989), can change a timing result.
# For the RabbitMQ outage step (#698), `docker compose stop|start rabbitmq` keeps the file rabbitmq-stopped, and
# the stub curl answers as NotificationService does through the gateway: /health 503 while it is stopped, else
# 200. STUB_HEALTH_STOPPED, STUB_LIVE_STOPPED and STUB_HEALTH_AFTER replace those codes. It also answers the
# log-ins, joining, the class schedule and reserving (201, or STUB_RESERVE_RABBITMQ_STOPPED while rabbitmq is stopped),
# and the Medlem's notification log, which gets the outage step's ReservationMade once rabbitmq is started (#980;
# STUB_NOTIFIED=0 never delivers it; STUB_LOGIN replaces the log-ins' 200). The Medlem's pause answers 200
# (STUB_PAUSE_RABBITMQ_STOPPED while rabbitmq is stopped) and, once rabbitmq is started, adds a MembershipPaused to the
# Medlem's notification log (#1032, #1108; STUB_PAUSE_DELIVERED=0 never does); ending it answers STUB_END_PAUSE or 200.
# For the Membership outage step (#979), `docker compose stop|start membership-svc` keeps the file membership-stopped
# (stop fails when STUB_STOP_FAILS=1), and the stub curl answers the step's requests as the services do: the class
# schedule, reserving (503 MembershipUnavailable while stopped, else 201) and /health. The schedule has two class
# sessions with a free seat, because the RabbitMQ step reserves in the second ("cs-1") and the Membership step in the
# one before it ("open"): a member can't hold two seats in one. Each STUB_* variable in the stub replaces one status or body.
# STUB_SERVICES is what `docker compose ps --status running --services` prints; it defaults to mock-server, the service
# the mock-tests and payment collections need (#1087).
mkdir -p "$work/bin"
cat > "$work/bin/clock" <<'EOF'
#!/usr/bin/env bash
cat "${CALLS}.clock" 2>/dev/null || echo 0
EOF
cat > "$work/bin/docker" <<'EOF'
#!/usr/bin/env bash
echo "docker $* (in ${PWD##*/})" >> "$CALLS"
if [ -n "${STUB_SLOW_COMPOSE:-}" ] && [[ " $* " == *" $STUB_SLOW_COMPOSE "* ]]; then
  echo $(( $(cat "$CALLS.clock" 2>/dev/null || echo 0) + 2 )) > "$CALLS.clock"
fi
if [ "${STUB_UP_FAILS:-0}" = 1 ] && [[ " $* " == *" up "* ]]; then exit 1; fi
if [[ " $* " == *" ps "* ]]; then echo "${STUB_SERVICES:-mock-server}"; fi
if [[ " $* " == *" stop rabbitmq "* ]]; then : > "$CALLS.rabbitmq-stopped"; fi
if [[ " $* " == *" start rabbitmq "* ]]; then rm -f "$CALLS.rabbitmq-stopped"; : > "$CALLS.rabbitmq-restarted"; fi
if [[ " $* " == *" stop membership-svc "* ]]; then
  [ "${STUB_STOP_FAILS:-0}" = 1 ] && exit 1
  : > "$CALLS.membership-stopped"
fi
if [[ " $* " == *" start membership-svc "* ]]; then rm -f "$CALLS.membership-stopped"; fi
# The backup and restore step (#1150): mongodump prints an archive, dropping the booking database keeps the file
# booking-dropped, and mongorestore reads the archive and brings it back (STUB_RESTORE_LOSES=1: it doesn't)
if [[ " $* " == *mongodump* ]]; then printf 'made-up archive'; fi
if [[ " $* " == *dropDatabase* ]]; then : > "$CALLS.booking-dropped"; fi
if [[ " $* " == *mongorestore* ]]; then
  cat > /dev/null
  [ "${STUB_RESTORE_LOSES:-0}" = 1 ] || rm -f "$CALLS.booking-dropped"
fi
exit 0
EOF
cat > "$work/bin/curl" <<'EOF'
#!/usr/bin/env bash
url=${*: -1}
method=GET
[[ " $* " == *" -X POST "* ]] && method=POST
[[ " $* " == *" -X PUT "* ]] && method=PUT
[[ " $* " == *" -X DELETE "* ]] && method=DELETE
# A PUT's body is logged after its url, so a case can check what was sent
data='' previous=''
for argument in "$@"; do [ "$previous" = --data ] && data=" $argument"; previous=$argument; done
case $method in
  GET) echo "curl $url" >> "$CALLS" ;;
  PUT) echo "curl PUT $url$data" >> "$CALLS" ;;
  *) echo "curl $method $url" >> "$CALLS" ;;
esac
code=200 body=''
membership_stopped=0
[ -f "$CALLS.membership-stopped" ] && membership_stopped=1
schedule='[{"id":"full","freeSeats":0,"isCancelled":false},{"id":"cancelled","freeSeats":5,"isCancelled":true},{"id":"open","freeSeats":5,"isCancelled":false},{"id":"cs-1","freeSeats":3,"isCancelled":false}]'
unavailable='{"code":"MembershipUnavailable"}'
case $url in
  */api/identity/tokens) body='{"accessToken":"stub-token"}'; code=${STUB_LOGIN:-200} ;;
  */api/membership/members) code=${STUB_JOIN:-201}; body=${STUB_JOIN_BODY:-} ;;
  */api/membership/members/me/pause)
    if [ "$method" = DELETE ]; then
      code=${STUB_END_PAUSE:-200}
    elif [ -f "$CALLS.rabbitmq-stopped" ]; then
      code=${STUB_PAUSE_RABBITMQ_STOPPED:-200}
      [ "$code" = 200 ] && : > "$CALLS.paused"
    fi
    ;;
  */api/booking/class-sessions)
    body=${STUB_SCHEDULE:-$schedule}
    [ "$membership_stopped" = 1 ] && code=${STUB_SCHEDULE_STOPPED:-200}
    ;;
  */reservations)
    if [ "$membership_stopped" = 1 ]; then
      code=${STUB_RESERVE_MEMBERSHIP_STOPPED:-503}
      body=${STUB_RESERVE_MEMBERSHIP_STOPPED_BODY:-$unavailable}
      # A slow answer moves the fake clock on (#991)
      [ -n "${STUB_RESERVE_MEMBERSHIP_STOPPED_SECONDS:-}" ] && echo $(( $(cat "$CALLS.clock" 2>/dev/null || echo 0) + STUB_RESERVE_MEMBERSHIP_STOPPED_SECONDS )) > "$CALLS.clock"
    elif [ -f "$CALLS.rabbitmq-stopped" ]; then
      code=${STUB_RESERVE_RABBITMQ_STOPPED:-201}
      body='{"classSessionId":"cs-1","memberId":"member-1"}'
      : > "$CALLS.reserved"
    else
      code=${STUB_RESERVE_AFTER:-201}
    fi
    ;;
  */api/booking/reservations/mine)
    # The Membership step's reservation, until the booking database is dropped (#1150), and the RabbitMQ step's
    body=''
    [ -f "$CALLS.booking-dropped" ] || body='{"classSessionId":"open"}'
    if [ -f "$CALLS.reserved" ]; then
      body="${body:+$body,}"'{"classSessionId":"cs-1"}'
    fi
    body='{"reservations":['"$body"']}'

    ;;
  */api/booking/health)
    [ "$membership_stopped" = 1 ] && code=${STUB_BOOKING_HEALTH_STOPPED:-200}
    ;;
  */api/membership/health) code=${STUB_MEMBERSHIP_HEALTH_AFTER:-200} ;;
  */notifications\?memberId=*)
    # One ReservationMade from the collections; the outage step's one is delivered once rabbitmq is back
    body='[{"kind":"ReservationMade"},{"kind":"ReservationCancelled"}'
    if [ -f "$CALLS.reserved" ] && [ -f "$CALLS.rabbitmq-restarted" ] && [ "${STUB_NOTIFIED:-1}" = 1 ]; then
      body="$body"',{"kind":"ReservationMade"}'
    fi
    # The pause made while rabbitmq is stopped reaches Notification once it is started (#1032)
    if [ -f "$CALLS.paused" ] && [ -f "$CALLS.rabbitmq-restarted" ] && [ "${STUB_PAUSE_DELIVERED:-1}" = 1 ]; then
      body="$body"',{"kind":"MembershipPaused"}'
    fi
    body="$body]"
    ;;
esac
# NotificationService's health, through the gateway; Booking's and Membership's /health are answered above
if [[ $url == */api/booking/* || $url == */api/membership/* ]]; then :
elif [ -f "$CALLS.rabbitmq-stopped" ]; then
  case $url in
    */health/live) code=${STUB_LIVE_STOPPED:-200} ;;
    */health) code=${STUB_HEALTH_STOPPED:-503} ;;
  esac
elif [ -f "$CALLS.rabbitmq-restarted" ]; then
  case $url in */health) code=${STUB_HEALTH_AFTER:-200} ;; esac
fi
if [[ " $* " == *" --output /dev/null "* ]]; then printf '%s' "$code"; else printf '%s\n%s' "$body" "$code"; fi
EOF
cat > "$work/bin/newman" <<'EOF'
#!/usr/bin/env bash
echo "newman $*" >> "$CALLS"
[[ "$*" == *slow* ]] && echo $(( $(cat "$CALLS.clock" 2>/dev/null || echo 0) + 1 )) > "$CALLS.clock"
[[ "$*" == *failing* ]] && exit 1
exit 0
EOF
# The RabbitMQ step checks that the runner knows Europe/Copenhagen (#1295): the stub answers CET, or STUB_ZONE, to
# date +%Z, so the cases pass where the runner has no time zone data (Git Bash); any other call is the real date
real_date=$(command -v date)
cat > "$work/bin/date" <<EOF
#!/usr/bin/env bash
if [ "\$*" = "+%Z" ]; then echo "\${STUB_ZONE:-CET}"; exit 0; fi
exec "$real_date" "\$@"
EOF
chmod +x "$work/bin/docker" "$work/bin/newman" "$work/bin/curl" "$work/bin/clock" "$work/bin/date"

# fixture: a repo with the compose folder and the Postman layout. Prints its path.
fixture() {
  local repo
  repo=$(mktemp -d "$work/repo.XXXXXX")
  mkdir -p "$repo/deploy/compose" "$repo/tests/postman/"{services,integration,e2e,mocks,environments}
  echo "PASSWORD=made-up" > "$repo/deploy/compose/.env.example"
  touch "$repo/deploy/compose/compose.yaml"
  cat > "$repo/tests/postman/environments/ci.postman_environment.json" <<'JSON'
{"values":[{"key":"medlemEmail","value":"medlem@example.test"},{"key":"medlemPassword","value":"made-up"},
 {"key":"adminEmail","value":"admin@example.test"},{"key":"adminPassword","value":"made-up"}]}
JSON
  touch "$repo/tests/postman/services/.gitkeep" "$repo/tests/postman/integration/.gitkeep" "$repo/tests/postman/e2e/.gitkeep"
  echo '{}' > "$repo/tests/postman/mocks/account-registration.mock.postman_collection.json"
  echo '{}' > "$repo/tests/postman/mocks/account-registration.mock-tests.postman_collection.json"
  echo "$repo"
}

# add <repo> <folder> <name>: a collection in tests/postman/<folder>/
add() { echo '{}' > "$1/tests/postman/$2/$3.postman_collection.json"; }

# run <repo>: runs the script, sets $status, $out and $calls; the step summary page goes to $summary
summary="$work/summary.md"
run() {
  : > "$work/calls"
  echo 0 > "$work/calls.clock"
  : > "$summary"
  rm -f "$work/calls.rabbitmq-stopped" "$work/calls.rabbitmq-restarted" "$work/calls.reserved" "$work/calls.membership-stopped" "$work/calls.booking-dropped" "$work/calls.paused"
  out=$(cd "$1" && PATH="$work/bin:$PATH" CALLS="$work/calls" GITHUB_STEP_SUMMARY="$summary" "$script" 2>&1)
  status=$?
  calls=$(cat "$work/calls")
}

# check <description> <condition...>
check() {
  local description=$1
  shift
  if "$@"; then
    echo "PASS  $description"
  else
    echo "FAIL  $description"
    echo "$out" | sed 's/^/      out: /'
    echo "$calls" | sed 's/^/      call: /'
    failures=$((failures + 1))
  fi
}
has_call() { grep -qE -- "$1" <<<"$calls"; }
no_call() { ! grep -qE -- "$1" <<<"$calls"; }
call_count() { [ "$(grep -cE -- "$1" <<<"$calls")" -eq "$2" ]; }

# 1. The stack: up with --wait in deploy/compose, down -v at the end, .env from .env.example
repo=$(fixture)
add "$repo" services booking
add "$repo" integration booking-membership
add "$repo" e2e booking-flow
run "$repo"
check "passes when every collection passes" [ "$status" -eq 0 ]
check "starts the stack with up -d --wait in deploy/compose" has_call '^docker compose --profile full up -d --wait \(in compose\)$'
check "stops the stack with down -v" has_call '^docker compose --profile full down -v \(in compose\)$'
check "stops the stack last" bash -c '[[ "$(tail -1 <<<"$1")" == "docker compose --profile full down -v"* ]]' _ "$calls"
check "uses .env.example as .env, changing only the CI log-in burst (#556)" bash -c 'diff <(grep -v "^LOGIN_RATE_BURST=\|^$" "$1") <(grep -v "^LOGIN_RATE_BURST=\|^$" "$2") >/dev/null' _ "$repo/deploy/compose/.env.example" "$repo/deploy/compose/.env"

# 2. The collections, with the ci environment and the three reporters
check "runs services/" has_call '^newman run tests/postman/services/booking\.postman_collection\.json '
check "runs integration/" has_call '^newman run tests/postman/integration/booking-membership\.postman_collection\.json '
check "runs e2e/" has_call '^newman run tests/postman/e2e/booking-flow\.postman_collection\.json '
check "runs the mock tests" has_call '^newman run tests/postman/mocks/account-registration\.mock-tests\.postman_collection\.json '
check "doesn't run the collection behind the mock server" no_call 'account-registration\.mock\.postman_collection'
check "runs 4 collections, skipping .gitkeep, and the mock tests once more against the public mock (#279)" call_count '^newman run' 5
check "every run uses environments/ci" call_count '^newman run .* -e tests/postman/environments/ci\.postman_environment\.json( |$)' 4
check "every run uses the cli, junit and htmlextra reporters" call_count '^newman run .* -r cli,junit,htmlextra( |$)' 5
check "the HTML report goes to newman-reports/" has_call '--reporter-htmlextra-export newman-reports/e2e-booking-flow\.html'
check "the JUnit report goes to newman-reports/" has_call '--reporter-junit-export newman-reports/e2e-booking-flow\.xml'

# 3. A failing collection fails the job, and the other collections still run
repo=$(fixture)
add "$repo" services failing
add "$repo" services membership
run "$repo"
check "a failing collection fails the job" [ "$status" -ne 0 ]
check "the collections after it still run" has_call 'services/membership\.postman_collection\.json'
check "the stack is stopped after a failure" has_call '^docker compose --profile full down -v'

# 4. The stack doesn't start: no collection runs, the job fails, and the stack is stopped
repo=$(fixture)
add "$repo" services booking
STUB_UP_FAILS=1 run "$repo"
check "a stack that doesn't start fails the job" [ "$status" -ne 0 ]
check "no collection runs without the stack" no_call '^newman'
check "the stack is stopped after a failed start" has_call '^docker compose --profile full down -v'

# 5. API_TESTS_BUILD=1 rebuilds the fitlife/*:local images; without it the command is the same as before (#284)
repo=$(fixture)
add "$repo" services booking
API_TESTS_BUILD=1 run "$repo"
check "API_TESTS_BUILD=1 starts the stack with up -d --wait --build" has_call '^docker compose --profile full up -d --wait --build \(in compose\)$'
check "API_TESTS_BUILD=1 still passes" [ "$status" -eq 0 ]
repo=$(fixture)
add "$repo" services booking
API_TESTS_BUILD=0 run "$repo"
check "API_TESTS_BUILD=0 doesn't build" has_call '^docker compose --profile full up -d --wait \(in compose\)$'

# 6. Every collection logs in, and the gateway's log-in burst (.env.example: 10) must cover all of them
#    in one run, or the collection after the limit gets 429 (#556). 11 log-ins here, one more than .env.example allows.
#    A password change (PUT .../accounts/me/password, #1195) is in the same zone, so it counts as a log-in.
repo=$(fixture)
printf 'LOGIN_RATE_BURST=10\n' >> "$repo/deploy/compose/.env.example"
logins=$(for _ in $(seq 11); do printf '{"request":{"method":"POST","url":{"raw":"{{baseUrl}}/api/identity/tokens"}}},'; done)
echo "{\"item\":[${logins%,}]}" > "$repo/tests/postman/services/logins.postman_collection.json"
run "$repo"
burst=$(sed -n 's/^LOGIN_RATE_BURST=//p' "$repo/deploy/compose/.env")
logins_in_run=$(grep -hoE 'identity/(tokens|accounts/me/password)' "$repo"/tests/postman/*/*.postman_collection.json | wc -l)
check "the CI stack's log-in burst covers every log-in of one run" bash -c '[ -n "$1" ] && [ "$1" -ge "$2" ]' _ "$burst" "$logins_in_run"
check "the run with 11 log-ins still passes" [ "$status" -eq 0 ]

# 6b. The repo's own collections: the burst the CI stack gets covers the log-ins they make in one run (#556)
repo=$(fixture)
for collection in "$here"/../../tests/postman/*/*.postman_collection.json; do
  mkdir -p "$repo/tests/postman/$(basename "$(dirname "$collection")")"
  cp "$collection" "$repo/tests/postman/$(basename "$(dirname "$collection")")/"
done
run "$repo"
burst=$(sed -n 's/^LOGIN_RATE_BURST=//p' "$repo/deploy/compose/.env")
repo_logins=$(grep -hoE 'identity/(tokens|accounts/me/password)' "$here"/../../tests/postman/*/*.postman_collection.json | wc -l)
check "the CI burst covers the log-ins of this repo's collections in one run ($repo_logins)" bash -c '[ -n "$1" ] && [ "$1" -ge "$2" ]' _ "$burst" "$repo_logins"
check "this repo's collections pass with the CI burst" [ "$status" -eq 0 ]


# 7. The mock tests run against the local mock in compose (environments/ci) and once more against the public Postman Mock
#    Server (environments/local), whose report is the evidence the project needs. A failure there only warns (#279).
repo=$(fixture)
run "$repo"
check "the mock tests run against the public Postman Mock Server with environments/local" \
  has_call '^newman run tests/postman/mocks/account-registration\.mock-tests\.postman_collection\.json -e tests/postman/environments/local\.postman_environment\.json '
check "the public run has its own report" has_call '--reporter-htmlextra-export newman-reports/mocks-public-account-registration\.mock-tests\.html'
repo=$(fixture)
echo '{}' > "$repo/tests/postman/mocks/failing.mock-tests.postman_collection.json"
run "$repo"
check "a failing mock-tests collection still fails the job against the local mock" [ "$status" -ne 0 ]
repo=$(fixture)
cp "$work/bin/newman" "$work/newman.default"
cat > "$work/bin/newman" <<'EOF'
#!/usr/bin/env bash
echo "newman $*" >> "$CALLS"
[[ "$*" == *local.postman_environment* ]] && exit 1
exit 0
EOF
run "$repo"
cp "$work/newman.default" "$work/bin/newman"
check "a failure against the public Postman Mock Server doesn't fail the job" [ "$status" -eq 0 ]
check "a failure against the public Postman Mock Server is a warning" grep -qF "::warning" <<<"$out"

# 8. The repo's own collections assert status codes and bodies, never response times: a timing
#    assertion against a mock server on the internet depends on the network, not on the code (#135)
timed=$(grep -rlE 'responseTime' "$here/../../tests/postman" --include='*.postman_collection.json' || true)
check "no collection asserts a response time" [ -z "$timed" ]

# 9. The collections use the glossary's names: sign-up creates an Account (Konto), and "User" is in its
#    Avoid column (GLOSSARY.md, #128). A technical name such as the User-Agent header is fine.
#    The local mock server's mappings are generated from the collections (#279), so they follow.
avoided=$(grep -rniE 'user' "$here/../../tests/postman" "$here/../../deploy/compose/mock-server" | grep -viE 'user-agent' || true)
check "no collection, mapping or README uses \"user\" for an account" [ -z "$avoided" ]

# 10. Timing (#703): the summary lists every collection with its seconds and the total against the budget,
#     the run's summary page gets the same table, and a run over the budget fails with a line naming the
#     budget and the total. The fake clock moves on a second for a collection named *slow*.
repo=$(fixture)
add "$repo" services slow
add "$repo" services quick
API_TESTS_CLOCK="$work/bin/clock" run "$repo"
check "the timing summary lists a slow collection with its seconds" grep -qE '^  services-slow: [1-9][0-9]*s$' <<<"$out"
check "the timing summary lists a quick collection with 0s" grep -qE '^  services-quick: [0-9]+s$' <<<"$out"
check "the timing summary lists the public mock run too" grep -qE '^  mocks-public-account-registration\.mock-tests: [0-9]+s$' <<<"$out"
check "the timing summary lists the total against the default 360s budget" grep -qE '^  total: [1-9][0-9]*s of the 360s budget$' <<<"$out"
check "the run's summary page lists each collection with its seconds" grep -qE '^\| services-slow \| [1-9][0-9]* \|$' "$summary"
check "the run's summary page lists the total" grep -qE '^\| \*\*Total\*\* \| \*\*[1-9][0-9]*\*\* \|$' "$summary"

repo=$(fixture)
add "$repo" services slow
API_TESTS_CLOCK="$work/bin/clock" API_TESTS_BUDGET_SECONDS=0 run "$repo"
check "a run over the time budget fails" [ "$status" -ne 0 ]
check "a run over the time budget names the budget and the total" grep -qE 'the run took [1-9][0-9]*s in total, over the 0s budget' <<<"$out"

# 11. The budget covers the whole run (#809): a slow stack start counts, with every collection fast, and so
#     does stopping the stack. A budget of 1s, which the quick collections alone stay within.
repo=$(fixture)
add "$repo" services quick
API_TESTS_CLOCK="$work/bin/clock" STUB_SLOW_COMPOSE=up API_TESTS_BUDGET_SECONDS=1 run "$repo"
check "a slow stack start alone puts the run over the budget" [ "$status" -ne 0 ]
check "the timing summary lists the stack start with its seconds" grep -qE '^  stack start: [2-9]s$' <<<"$out"
check "the run's summary page lists the stack start with its seconds" grep -qE '^\| stack start \| [2-9] \|$' "$summary"
check "the total includes the stack start" grep -qE '^  total: [2-9]s of the 1s budget$' <<<"$out"
repo=$(fixture)
add "$repo" services quick
API_TESTS_CLOCK="$work/bin/clock" STUB_SLOW_COMPOSE=down API_TESTS_BUDGET_SECONDS=1 run "$repo"
check "a slow stack stop alone puts the run over the budget" [ "$status" -ne 0 ]
check "the stack is stopped once" call_count '^docker compose --profile full down' 1

# 12. RabbitMQ goes away (#698): after the collections, /health on NotificationService answers 503 and /health/live
#     200 while rabbitmq is stopped, and /health 200 again once it is started. rabbitmq is started again also when
#     a check fails. The waits are 1s here (API_TESTS_OUTAGE_WAIT_SECONDS).
line_of() { grep -nE -m1 -- "$1" <<<"$calls" | cut -d: -f1; }
before() { local a b; a=$(line_of "$1"); b=$(line_of "$2"); [ -n "$a" ] && [ -n "$b" ] && [ "$a" -lt "$b" ]; }
gateway=http://localhost:8080/api/notification
repo=$(fixture)
add "$repo" services booking
API_TESTS_CLOCK="$work/bin/clock" API_TESTS_OUTAGE_WAIT_SECONDS=1 run "$repo"
check "a stack whose health follows RabbitMQ passes" [ "$status" -eq 0 ]
check "rabbitmq is stopped after the collections" before 'local\.postman_environment' '^docker compose --profile full stop rabbitmq \(in compose\)$'
check "/health is asked through the gateway while it is stopped" before '^docker compose --profile full stop rabbitmq' "^curl $gateway/health$"
check "/health/live is asked while it is stopped" before "^curl $gateway/health/live$" '^docker compose --profile full start rabbitmq'
check "rabbitmq is started again before the stack is stopped" before '^docker compose --profile full start rabbitmq' '^docker compose --profile full down'
check "the timing summary lists the outage step" grep -qE '^  rabbitmq outage: [0-9]+s$' <<<"$out"

repo=$(fixture)
STUB_HEALTH_STOPPED=200 API_TESTS_OUTAGE_WAIT_SECONDS=1 run "$repo"
check "/health that stays 200 with RabbitMQ stopped fails the run" [ "$status" -ne 0 ]
check "it says what it waited for" grep -qF "::error::api-tests: $gateway/health answered 200, not 503" <<<"$out"
check "rabbitmq is started again after that failure" has_call '^docker compose --profile full start rabbitmq'

repo=$(fixture)
STUB_LIVE_STOPPED=503 API_TESTS_OUTAGE_WAIT_SECONDS=1 run "$repo"
check "/health/live that fails with RabbitMQ stopped fails the run" [ "$status" -ne 0 ]
check "it names /health/live" grep -qF "::error::api-tests: $gateway/health/live answered 503, not 200" <<<"$out"
check "rabbitmq is started again after that failure too" has_call '^docker compose --profile full start rabbitmq'

repo=$(fixture)
STUB_HEALTH_AFTER=503 API_TESTS_OUTAGE_WAIT_SECONDS=1 run "$repo"
check "/health that doesn't recover fails the run" [ "$status" -ne 0 ]
check "the stack is still stopped" has_call '^docker compose --profile full down -v'

# 13. No message is lost while RabbitMQ is down (#980): the demo Medlem reserves a seat while rabbitmq is stopped,
#     and once it is started the Medlem's notification log, which an Admin reads through the gateway, has one
#     ReservationMade more than right after the reservation.
booking=http://localhost:8080/api/booking
repo=$(fixture)
API_TESTS_OUTAGE_WAIT_SECONDS=1 run "$repo"
check "a reservation whose notification arrives after the outage passes" [ "$status" -eq 0 ]
check "the Medlem reserves while rabbitmq is stopped" before '^docker compose --profile full stop rabbitmq' "^curl POST $booking/class-sessions/cs-1/reservations$"
check "the reservation is made before rabbitmq is started" before "^curl POST $booking/class-sessions/cs-1/reservations$" '^docker compose --profile full start rabbitmq'
check "the notification log is read for the member the reservation names" has_call "^curl $gateway/notifications\\?memberId=member-1$"
last_after() { local a b; a=$(line_of "$1"); b=$(grep -nE -- "$2" <<<"$calls" | tail -1 | cut -d: -f1); [ -n "$a" ] && [ -n "$b" ] && [ "$a" -lt "$b" ]; }
check "the notification log is read again after rabbitmq is started" last_after '^docker compose --profile full start rabbitmq' "^curl $gateway/notifications\\?memberId=member-1$"

repo=$(fixture)
STUB_NOTIFIED=0 API_TESTS_OUTAGE_WAIT_SECONDS=1 run "$repo"
check "a notification that never arrives fails the run" [ "$status" -ne 0 ]
check "it says the notification is missing" grep -qF "::error::api-tests: the Medlem's notification log has no new ReservationMade" <<<"$out"

repo=$(fixture)
STUB_RESERVE_RABBITMQ_STOPPED=503 API_TESTS_OUTAGE_WAIT_SECONDS=1 run "$repo"
check "a reservation that fails while rabbitmq is stopped fails the run" [ "$status" -ne 0 ]
check "it names the reservation" grep -qF "::error::api-tests: reserving with rabbitmq stopped answered 503" <<<"$out"
check "rabbitmq is started again after that failure" has_call '^docker compose --profile full start rabbitmq'

repo=$(fixture)
STUB_LOGIN=401 API_TESTS_OUTAGE_WAIT_SECONDS=1 run "$repo"
check "a log-in that fails fails the run" [ "$status" -ne 0 ]
check "it names the log-in" grep -qF "::error::api-tests: the log-in of medlemEmail answered 401" <<<"$out"

# 14. Membership goes away (#979): after the RabbitMQ step, the demo Medlem logs in and joins, membership-svc is
#     stopped, the class schedule and Booking's /health still answer 200 and reserving answers 503
#     MembershipUnavailable; after the start the same reservation answers 201. membership-svc is started again also
#     when a check fails.
api=http://localhost:8080/api
reserve="^curl POST $api/booking/class-sessions/open/reservations$"
# between <first> <pattern> <last>: a call matching <pattern> comes after the first <first> and before the first <last>
between() {
  awk -v first="$1" -v pattern="$2" -v last="$3" \
    '!inside && $0 ~ first { inside = 1; next } inside && $0 ~ last { exit } inside && $0 ~ pattern { found = 1; exit } END { exit !found }' <<<"$calls"
}
stop='^docker compose --profile full stop membership-svc [(]in compose[)]$'
start='^docker compose --profile full start membership-svc [(]in compose[)]$'
repo=$(fixture)
add "$repo" services booking
run "$repo"
check "a stack where booking survives a stopped Membership passes" [ "$status" -eq 0 ]
check "Membership is stopped after the RabbitMQ step" before '^docker compose --profile full start rabbitmq' '^docker compose --profile full stop membership-svc'
check "the demo Medlem logs in before the stop" before "^curl POST $api/identity/tokens$" '^docker compose --profile full stop membership-svc'
check "the demo Medlem joins before the stop" before "^curl POST $api/membership/members$" '^docker compose --profile full stop membership-svc'
check "the class schedule is asked while Membership is stopped" between "$stop" "^curl $api/booking/class-sessions$" "$start"
check "a class session with a free seat is reserved while Membership is stopped" between "$stop" "$reserve" "$start"
check "the RabbitMQ step's class session is reserved only once: a member can't hold two seats in one (#979)" call_count "^curl POST $api/booking/class-sessions/cs-1/reservations$" 1
check "the Membership step reserves in its own class session, with Membership stopped and after the start" call_count "$reserve" 2
check "Booking's /health is asked while Membership is stopped" between "$stop" "^curl $api/booking/health$" "$start"
check "Membership's /health is awaited after the start" between "$start" "^curl $api/membership/health$" '^docker compose --profile full down'
check "the same reservation is made again after the start" between "$start" "$reserve" '^docker compose --profile full down'
check "the log says how long the 503 took" grep -qE 'reserving answered 503 MembershipUnavailable after [0-9]+ s' <<<"$out"
check "the timing summary lists the Membership step" grep -qE '^  membership outage: [0-9]+s$' <<<"$out"
check "the run's summary page lists the Membership step" grep -qE '^\| membership outage \| [0-9]+ \|$' "$summary"
burst=$(sed -n 's/^LOGIN_RATE_BURST=//p' "$repo/deploy/compose/.env")
check "the CI log-in burst also covers the step's own log-in (#556)" [ "$burst" -ge $((repo_logins + $(grep -cE "^curl POST $api/identity/tokens$" <<<"$calls"))) ]

# The 503 within the limit (#991): 5 s passes, 6 s fails. The fake clock moves on where the stub would wait.
repo=$(fixture)
API_TESTS_CLOCK="$work/bin/clock" STUB_RESERVE_MEMBERSHIP_STOPPED_SECONDS=5 run "$repo"
check "a 503 that takes 5 s passes" [ "$status" -eq 0 ]
check "the log says the 503 took 5 s" grep -qF 'reserving answered 503 MembershipUnavailable after 5 s' <<<"$out"

repo=$(fixture)
STUB_JOIN=409 STUB_JOIN_BODY='{"code":"AccountIsAlreadyAMember"}' run "$repo"
check "a demo Medlem who is already a member passes" [ "$status" -eq 0 ]

# A set-up that fails: the run fails and says what answered, and Membership is left running
setup_fails() {
  check "$1 fails the run" [ "$status" -ne 0 ]
  check "$1 is an error with what answered" grep -qF -- "::error::api-tests: $2" <<<"$out"
  check "$1 leaves Membership running" no_call '^docker compose --profile full stop membership-svc'
}
repo=$(fixture)
STUB_LOGIN=401 run "$repo"
setup_fails "a refused log-in" "the log-in of medlemEmail answered 401"
STUB_JOIN=409 STUB_JOIN_BODY='{"code":"SomethingElse"}' run "$repo"
setup_fails "another 409 on joining" 'joining answered 409 {"code":"SomethingElse"}'
STUB_SCHEDULE='[]' run "$repo"
setup_fails "a schedule with no free seat" "the class schedule has no class session with a free seat"

# A check that fails while Membership is stopped, or after the start
outage_fails() {
  check "$1 fails the run" [ "$status" -ne 0 ]
  check "$1 is an error with what answered" grep -qF -- "::error::api-tests: $2" <<<"$out"
  check "$1: Membership is started again" has_call '^docker compose --profile full start membership-svc'
  check "$1: the stack is still stopped" has_call '^docker compose --profile full down -v'
}
repo=$(fixture)
STUB_SCHEDULE_STOPPED=502 run "$repo"
outage_fails "a schedule that stops answering" "the class schedule with Membership stopped answered 502"
check "the other checks still run after a failed one" between "$stop" "^curl $api/booking/health$" "$start"
API_TESTS_CLOCK="$work/bin/clock" STUB_RESERVE_MEMBERSHIP_STOPPED_SECONDS=6 run "$repo"
outage_fails "a 503 that takes 6 s" "reserving with Membership stopped answered 503 after 6 s, over the 5 s limit"
STUB_RESERVE_MEMBERSHIP_STOPPED=201 STUB_RESERVE_MEMBERSHIP_STOPPED_BODY='{"memberId":"m"}' run "$repo"
outage_fails "a reservation made without Membership" 'reserving with Membership stopped answered 201 {"memberId":"m"}'
STUB_RESERVE_MEMBERSHIP_STOPPED_BODY='{"code":"Other"}' run "$repo"
outage_fails "a 503 with another code" 'reserving with Membership stopped answered 503 {"code":"Other"}'
STUB_RESERVE_MEMBERSHIP_STOPPED=000 STUB_RESERVE_MEMBERSHIP_STOPPED_BODY=' ' run "$repo"
outage_fails "a reservation that gets no answer" "reserving with Membership stopped answered 000"
STUB_BOOKING_HEALTH_STOPPED=503 run "$repo"
outage_fails "Booking turning unhealthy" "Booking's /health with Membership stopped answered 503"
STUB_RESERVE_AFTER=503 run "$repo"
outage_fails "no reservation after the start" "reserving after Membership started answered 503"
STUB_MEMBERSHIP_HEALTH_AFTER=503 API_TESTS_OUTAGE_WAIT_SECONDS=1 run "$repo"
outage_fails "a Membership that doesn't come back" "$api/membership/health answered 503, not 200"
STUB_STOP_FAILS=1 run "$repo"
outage_fails "a Membership that can't be stopped" "membership-svc couldn't be stopped"

# 13b. A pause is not lost while RabbitMQ is down (#1032): the demo Medlem pauses all of next month (#1108), while
#      rabbitmq is stopped, and gets 200; once it is started the Medlem's notification log has a new MembershipPaused,
#      as Membership kept it until RabbitMQ took it. Then the pause is ended, so the Membership step can reserve.
pause="$api/membership/members/me/pause"
rabbitmq_stop='^docker compose --profile full stop rabbitmq'
rabbitmq_start='^docker compose --profile full start rabbitmq'
# Membership's today is the Danish date (#1295), and the pause is all of the Danish next month (#1108)
today=$(TZ=Europe/Copenhagen date +%F)
next_month=$(jq -rn --arg d "$today" '($d + "T00:00:00Z" | fromdate | gmtime) as $t | [$t[0], $t[1] + 1, 1, 0, 0, 0, 0, 0] | mktime | strftime("%Y-%m-%d")')
last_of_next_month=$(jq -rn --arg d "$today" '($d + "T00:00:00Z" | fromdate | gmtime) as $t | ([$t[0], $t[1] + 2, 1, 0, 0, 0, 0, 0] | mktime) - 86400 | strftime("%Y-%m-%d")')
repo=$(fixture)
API_TESTS_OUTAGE_WAIT_SECONDS=1 run "$repo"
check "a pause that is logged after the outage passes" [ "$status" -eq 0 ]
check "the Medlem pauses while rabbitmq is stopped" between "$rabbitmq_stop" "^curl PUT $pause " "$rabbitmq_start"
check "the pause is made after the outage reservation" before "^curl POST $api/booking/class-sessions/cs-1/reservations$" "^curl PUT $pause "
check "the pause starts on the 1st of next month, from the Danish date" grep -qE "^curl PUT $pause \{\"from\":\"$next_month\"," <<<"$calls"
check "the pause ends on the last day of next month" grep -qE "^curl PUT $pause .*\"to\":\"$last_of_next_month\"" <<<"$calls"
check "the notification log is read for the pause after rabbitmq is started" between "$rabbitmq_start" "^curl $gateway/notifications[?]memberId=member-1$" "^curl DELETE $pause$"
check "the pause is ended before Membership is stopped" before "^curl DELETE $pause$" "$stop"

# Without time zone data, date answers UTC for Europe/Copenhagen without a word, and the pause would be from the UTC date (#1295)
repo=$(fixture)
STUB_ZONE=UTC API_TESTS_OUTAGE_WAIT_SECONDS=1 run "$repo"
check "a runner without time zone data fails the run" [ "$status" -ne 0 ]
check "it says to install tzdata" grep -qF "::error::api-tests: no time zone data for Europe/Copenhagen (install tzdata)." <<<"$out"
check "rabbitmq isn't stopped without time zone data" no_call "$rabbitmq_stop"

repo=$(fixture)
STUB_PAUSE_RABBITMQ_STOPPED=503 API_TESTS_OUTAGE_WAIT_SECONDS=1 run "$repo"
check "a pause that fails while rabbitmq is stopped fails the run" [ "$status" -ne 0 ]
check "it names the pause" grep -qF "::error::api-tests: pausing with rabbitmq stopped answered 503" <<<"$out"
check "rabbitmq is started again after a failed pause" has_call "$rabbitmq_start"

repo=$(fixture)
STUB_PAUSE_DELIVERED=0 API_TESTS_OUTAGE_WAIT_SECONDS=1 run "$repo"
check "a pause that is never logged after the outage fails the run" [ "$status" -ne 0 ]
check "it says the pause notice is missing" grep -qF "::error::api-tests: the Medlem's notification log has no new MembershipPaused 1 s after rabbitmq started; Membership lost MembershipPaused." <<<"$out"
check "the pause is still ended after that failure" has_call "^curl DELETE $pause$"

repo=$(fixture)
STUB_END_PAUSE=409 API_TESTS_OUTAGE_WAIT_SECONDS=1 run "$repo"
check "a pause that can't be ended fails the run" [ "$status" -ne 0 ]
check "it names ending the pause" grep -qF "::error::api-tests: ending the pause answered 409" <<<"$out"

# The MongoDB backup and restore (#1150): after the outage steps the demo Medlem's reservation is backed up, the booking
# database is dropped, the archive restored, and the reservation is there again. The step prints the restore's milliseconds.
repo=$(fixture)
run "$repo"
dump='^docker compose exec -T mongodb .*mongodump'
drop='^docker compose exec -T mongodb .*dropDatabase'
restore='^docker compose exec -T mongodb .*mongorestore'
check "the backup step passes" [ "$status" -eq 0 ]
check "it backs up after the Membership step" before '^docker compose --profile full start membership-svc' "$dump"
check "it drops the booking database after the backup" before "$dump" "$drop"
check "it restores after the drop, before the stack stops" between "$drop" "$restore" '^docker compose --profile full down'
check "the drop names the booking database only" grep -qE "getSiblingDB\\(.{0,2}booking.{0,2}\\)\\.dropDatabase" <<<"$calls"
check "the Medlem's reservations are asked after the restore" between "$restore" "^curl $api/booking/reservations/mine$" '^docker compose --profile full down'
check "the log says how long the restore took, in milliseconds" grep -qE '^The MongoDB restore took [0-9]+ ms\.$' <<<"$out"
check "no MongoDB call passes a password argument" bash -c '! grep -E "^docker compose exec -T mongodb" <<<"$1" | grep -qF -- "--password"' _ "$calls"
check "the dump reads the root password from a config file" bash -c 'grep -E "$1" <<<"$2" | grep -qF -- --config' _ "$dump" "$calls"
check "the restore reads the root password from a config file" bash -c 'grep -E "$1" <<<"$2" | grep -qF -- --config' _ "$restore" "$calls"
check "the timing summary lists the backup step" grep -qE '^  mongodb backup and restore: [0-9]+s$' <<<"$out"
check "the archive is not left in the repo" bash -c '[ -z "$(ls "$1"/backups 2>/dev/null)" ]' _ "$repo"

repo=$(fixture)
STUB_RESTORE_LOSES=1 run "$repo"
check "a reservation that isn't back after the restore fails the run" [ "$status" -ne 0 ]
check "it says the reservation is missing after the restore" grep -qF '::error::api-tests: the reservation on open is not there after the restore' <<<"$out"
check "the stack is still stopped after a failed restore" has_call '^docker compose --profile full down -v'

# 15. A local .env made before #1009 has no COMPOSE_PROFILES line, so a plain up starts only the light stack,
#     without loki, grafana and mock-server: the script asks for the full profile itself (#1087).
repo=$(fixture)
printf 'COMPOSE_PROFILES=full\n' >> "$repo/deploy/compose/.env.example"
printf 'PASSWORD=made-up\n' > "$repo/deploy/compose/.env"
add "$repo" services booking
run "$repo"
check "an older local .env without COMPOSE_PROFILES still starts the full stack" \
  has_call '^docker compose --profile full up -d --wait \(in compose\)$'
check "the stack is stopped with the full profile too" has_call '^docker compose --profile full down -v \(in compose\)$'
check "the older local .env is kept" grep -qx 'PASSWORD=made-up' "$repo/deploy/compose/.env"

# The mock-tests and payment collections need the mock server; when it isn't running, the run names it and the
# profile it is in, not just newman's connection errors (#1087).
repo=$(fixture)
add "$repo" services booking
STUB_SERVICES=rabbitmq run "$repo"
check "a run without the mock server fails" [ "$status" -ne 0 ]
check "it names the mock server" grep -qF "::error::api-tests: the mock-server isn't running" <<<"$out"
check "it names the compose profile full" grep -qF 'compose profile full' <<<"$out"

exit "$failures"
