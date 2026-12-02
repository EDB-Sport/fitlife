#!/usr/bin/env bash
# Tests for tools/dev/preview.sh (issue #521). Fake git, gh and docker (passed as GIT, GH and DOCKER) log their
# calls and answer from fixtures in a temp directory, so no case needs Docker, GitHub or a real worktree.
# The stack it starts is the light one by default (the empty COMPOSE_PROFILES) and the full one with --full (#1009).
# Usage: tools/dev/preview.test.sh   (from anywhere in the repo; VERBOSE=1 for the PASS lines; exit 0 = all cases pass)
. "$(dirname "${BASH_SOURCE[0]}")/../ci/test-report.sh"
set -uo pipefail

root=$(git -C "$(dirname "$0")" rev-parse --show-toplevel) || exit 2
script="$root/tools/dev/preview.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
failures=0

# Fake gh: `pr view` prints $FAKE_DIR/pr.txt, what its --jq makes of the PR (or fails when there is none, as gh does).
cat >"$work/gh" <<'FAKE'
#!/usr/bin/env bash
echo "gh $*" >>"$FAKE_DIR/calls"
[ -f "$FAKE_DIR/pr.txt" ] || { echo "GraphQL: Could not resolve to a PullRequest with the number of $3." >&2; exit 1; }
cat "$FAKE_DIR/pr.txt"
FAKE
# Fake git: the caller's checkout is $FAKE_DIR/repo; `worktree add` makes the folder with the compose files.
cat >"$work/git" <<'FAKE'
#!/usr/bin/env bash
echo "git $*" >>"$FAKE_DIR/calls"
args=" $* "
case "$args" in
  *" rev-parse --show-toplevel "*) echo "$FAKE_DIR/repo" ;;
  *" worktree add "*)
    dir=${@: -2:1}
    mkdir -p "$dir/deploy/compose"
    printf 'GATEWAY_PORT=8080\nDEMO_MEDLEM_PASSWORD=change-me-demo-medlem\n' >"$dir/deploy/compose/.env.example"
    ;;
esac
exit 0
FAKE
# Fake docker: logs the folder it runs in, its arguments and the COMPOSE_PROFILES it got (<unset> when unset,
# empty when the script emptied it); answers `ps` from $FAKE_DIR/stacks, one "<compose project>|<createdAt>" line
# per running container; the other calls exit $FAKE_DOCKER_EXIT.
cat >"$work/docker" <<'FAKE'
#!/usr/bin/env bash
echo "docker $* (in $PWD) (COMPOSE_PROFILES=${COMPOSE_PROFILES-<unset>})" >>"$FAKE_DIR/calls"
case " $* " in
  *" ps "*)
    [ -f "$FAKE_DIR/stacks" ] && cat "$FAKE_DIR/stacks"
    exit 0
    ;;
esac
exit "${FAKE_DOCKER_EXIT:-0}"
FAKE
chmod +x "$work/gh" "$work/git" "$work/docker"

# new_case [state]: a fresh fixture directory with an open (or <state>) PR 42 whose head is abc123
new_case() {
  fx=$(mktemp -d "$work/case.XXXXXX")
  mkdir -p "$fx/repo"
  printf '%s feature/42-x abc123\n' "${1:-OPEN}" >"$fx/pr.txt"
  : >"$fx/calls"
}

# stacks <line...>: what `docker ps` reports as running containers: "<compose project>|<createdAt>".
stacks() {
  printf '%s\n' "$@" >"$fx/stacks"
}

# run [args...]: runs the script with the fakes; sets out, status and calls. COMPOSE_PROFILES is removed from the
# environment, so a value in the caller's shell can't stand in for what the script sets (or doesn't).
run() {
  out=$(cd "$fx/repo" && env -u COMPOSE_PROFILES FAKE_DIR="$fx" GH="$work/gh" GIT="$work/git" DOCKER="$work/docker" \
    PREVIEW_DIR="$fx/previews" "$script" "$@" 2>&1)
  status=$?
  calls=$(cat "$fx/calls")
}

# test_report_captured: what a red case shows under its FAIL line; the shared expect calls this hook (#1079 review).
test_report_captured() {
  test_report_tail out "${out-}"
  test_report_tail call "${calls-}"
}

has() { grep -qF -- "$1" <<<"$out"; }
has_call() { grep -qF -- "$1" <<<"$calls"; }
no_call() { ! grep -qF -- "$1" <<<"$calls"; }

new_case
run 42
expect "an open PR: exit 0" test "$status" = 0
expect "fetches the PR head" has_call "git fetch origin pull/42/head"
expect "makes a worktree of the head outside the caller's checkout" has_call "git worktree add --detach $fx/previews/fitlife-pr-42 abc123"
expect "says where the worktree is" has "$fx/previews/fitlife-pr-42"
expect "runs compose with --build and --wait in deploy/compose of the worktree, under its own project name" \
  has_call "docker compose -p fitlife-pr-42 up -d --build --wait (in $fx/previews/fitlife-pr-42/deploy/compose)"
expect "the default is the light set: COMPOSE_PROFILES is emptied for compose, whatever .env or the shell says" \
  has_call "docker compose -p fitlife-pr-42 up -d --build --wait (in $fx/previews/fitlife-pr-42/deploy/compose) (COMPOSE_PROFILES=)"
expect "the default doesn't enable the full profile" no_call "--profile full"
expect "says it starts the light stack" has "Starting the light stack"
expect "a missing .env is created from .env.example" test -f "$fx/previews/fitlife-pr-42/deploy/compose/.env"
expect "prints the URL" has "http://localhost:8080"
expect "prints the demo log-ins" has "medlem@fitlife.example, traener@fitlife.example, admin@fitlife.example"
expect "says where the passwords are" has "DEMO_MEDLEM_PASSWORD, DEMO_TRAENER_PASSWORD and DEMO_ADMIN_PASSWORD in $fx/previews/fitlife-pr-42/deploy/compose/.env"
expect "says a first start can take about 10 minutes" has "about 10 minutes"
expect "says how to stop it" has "docker compose -p fitlife-pr-42 down"
expect "says how to remove the worktree" has "git worktree remove --force $fx/previews/fitlife-pr-42"
expect "doesn't touch the caller's checkout (no checkout, switch, reset or stash)" no_call "git checkout"
expect "doesn't switch the caller's branch" no_call "git switch"

new_case
mkdir -p "$fx/previews/fitlife-pr-42/deploy/compose"
printf 'GATEWAY_PORT=9090\n' >"$fx/previews/fitlife-pr-42/deploy/compose/.env"
run 42
expect "a second run moves the existing worktree to the new head" has_call "git -C $fx/previews/fitlife-pr-42 checkout --detach abc123"
expect "an existing .env is kept" grep -qxF "GATEWAY_PORT=9090" "$fx/previews/fitlife-pr-42/deploy/compose/.env"
expect "the URL follows GATEWAY_PORT in .env" has "http://localhost:9090"

new_case
run 42 --full
expect "the --full flag: exit 0" test "$status" = 0
expect "the --full flag starts every container through the profile" \
  has_call "docker compose --profile full -p fitlife-pr-42 up -d --build --wait (in $fx/previews/fitlife-pr-42/deploy/compose)"
expect "the --full flag doesn't clear COMPOSE_PROFILES" has_call "(COMPOSE_PROFILES=<unset>)"
expect "the --full flag says it starts the full stack" has "Starting the full stack"
expect "the --full flag still creates the .env" test -f "$fx/previews/fitlife-pr-42/deploy/compose/.env"

new_case
stacks "fitlife|2026-12-01 08:00:00 +0000 UTC" \
  "fitlife-pr-41|2026-12-01 10:00:00 +0000 UTC" \
  "fitlife-pr-42|2026-12-02 09:00:00 +0000 UTC"
run 43
expect "two preview stacks up: exit 3, the documented refusal" test "$status" = 3
expect "two preview stacks up: names the stacks" has "fitlife-pr-41,fitlife-pr-42"
expect "two preview stacks up: prints the down -v command for the oldest" has "docker compose -p fitlife-pr-41 down -v"
expect "two preview stacks up: doesn't fetch the new PR" no_call "git fetch"
expect "two preview stacks up: doesn't make a worktree" no_call "git worktree add"
expect "two preview stacks up: doesn't start a stack" no_call "docker compose -p fitlife-pr-43 up"

new_case
stacks "fitlife-pr-41|2026-12-01 10:00:00 +0000 UTC"
run 42
expect "one preview stack up: starts normally" test "$status" = 0
expect "one preview stack up: starts the new stack" has_call "docker compose -p fitlife-pr-42 up -d --build --wait"

new_case
rm "$fx/pr.txt"
run 42
expect "a PR that isn't found: non-zero exit" test "$status" != 0
expect "a PR that isn't found: one line" test "$(wc -l <<<"$out" | tr -d ' ')" = 1
expect "a PR that isn't found: no compose" no_call "docker"

new_case MERGED
run 42
expect "a closed or merged PR: non-zero exit" test "$status" != 0
expect "a closed or merged PR: says its state in one line" test "$out" = "error: PR #42 is MERGED, not open"
expect "a closed or merged PR: no compose" no_call "docker"

new_case
FAKE_DOCKER_EXIT=1 run 42
expect "compose fails: non-zero exit" test "$status" != 0
expect "compose fails: stops what started with down -v" \
  has_call "docker compose -p fitlife-pr-42 down -v (in $fx/previews/fitlife-pr-42/deploy/compose)"

new_case
mkdir -p "$fx/previews/fitlife-pr-42/deploy/compose"
run --down 42
expect "--down: exit 0" test "$status" = 0
expect "--down: stops the stack with down -v in its worktree" \
  has_call "docker compose -p fitlife-pr-42 down -v (in $fx/previews/fitlife-pr-42/deploy/compose)"
expect "--down: removes the worktree" has_call "git worktree remove --force $fx/previews/fitlife-pr-42"
expect "--down: doesn't ask GitHub for the PR" no_call "gh pr"
expect "--down: doesn't touch the caller's checkout" no_call "git checkout"
expect "--down: leaves the owner's own stack (project fitlife) alone" no_call "compose -p fitlife "
expect "--down: doesn't start a stack" no_call "docker compose -p fitlife-pr-42 up"

new_case
mkdir -p "$fx/previews/fitlife-pr-42/deploy/compose"
FAKE_DOCKER_EXIT=1 run --down 42
expect "--down when compose fails: exit 1" test "$status" = 1
expect "--down when compose fails: tried down -v" has_call "docker compose -p fitlife-pr-42 down -v"
expect "--down when compose fails: keeps the worktree for a retry" no_call "git worktree remove"

new_case
run 42 --all
expect "a flag other than --full: usage and exit 2" test "$status" = 2
expect "a flag other than --full: no compose" no_call "docker"

new_case
run
expect "no PR number: usage and exit 2" test "$status" = 2

new_case
run --down
expect "no PR number after --down: usage and exit 2" test "$status" = 2
expect "no PR number after --down: usage names --down" has "--down <pr number>"

exit $((failures > 0))
