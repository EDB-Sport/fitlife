#!/usr/bin/env bash
# Tests for tools/dev/docker-clean.sh (issue #671). A fake DOCKER answers from a fixture of containers, so no case
# needs Docker or a real Testcontainer.
# Usage: tools/dev/docker-clean.test.sh   (from anywhere in the repo; VERBOSE=1 for the PASS lines; exit 0 = all cases pass)
. "$(dirname "${BASH_SOURCE[0]}")/../ci/test-report.sh"
set -uo pipefail

root=$(git -C "$(dirname "$0")" rev-parse --show-toplevel) || exit 2
script="$root/tools/dev/docker-clean.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
failures=0

# Fake docker: logs its calls. `ps` prints the labelled containers in $FAKE_DIR/containers, in the script's --format,
# when the script asks for the Testcontainers label; `rm -f` succeeds. A fixture line is <labelled>|<name>|<image>|<createdAt>.
# FAKE_DOCKER_EXIT makes `ps` fail.
cat >"$work/docker" <<'FAKE'
#!/usr/bin/env bash
echo "docker $*" >>"$FAKE_DIR/calls"
case "$1" in
  ps)
    [ "${FAKE_DOCKER_EXIT:-0}" = 0 ] || exit "$FAKE_DOCKER_EXIT"
    grep -qF 'label=org.testcontainers.session-id' <<<"$*" || exit 0
    [ -f "$FAKE_DIR/containers" ] || exit 0
    while IFS='|' read -r labelled name image created; do
      [ "$labelled" = yes ] && echo "$name|$image|$created"
    done <"$FAKE_DIR/containers"
    ;;
  rm) exit 0 ;;
esac
exit 0
FAKE
chmod +x "$work/docker"

# stamp <minutes>: a Docker {{.CreatedAt}} value that many minutes ago, e.g. "2026-11-28 12:10:13 +0000 UTC".
# GNU date reads the epoch with -d, BSD date (macOS) with -r.
stamp() {
  local epoch=$(( $(date +%s) - $1 * 60 ))
  date -u -d "@$epoch" '+%Y-%m-%d %H:%M:%S +0000 UTC' 2>/dev/null \
    || date -u -r "$epoch" '+%Y-%m-%d %H:%M:%S +0000 UTC'
}

# new_case: a fresh fixture directory with no containers
new_case() {
  fx=$(mktemp -d "$work/case.XXXXXX")
  : >"$fx/containers"
  : >"$fx/calls"
}

# container <labelled yes|no> <name> <image> <minutes>: adds a container that old to this case's fixture
container() {
  printf '%s|%s|%s|%s\n' "$1" "$2" "$3" "$(stamp "$4")" >>"$fx/containers"
}

# run [args...]: runs the script with the fake docker; sets out, status and calls. case_path prepends a directory to
# PATH for the script (the BSD-date case).
run() {
  out=$(FAKE_DIR="$fx" DOCKER="$work/docker" PATH="${case_path:-$PATH}" "$script" "$@" 2>&1)
  status=$?
  calls=$(cat "$fx/calls")
}

# test_report_captured: what a red case shows under its FAIL line; the shared expect calls this hook (#1079 review).
test_report_captured() {
  test_report_tail out "${out-}"
  test_report_tail call "${calls-}"
}

has() { grep -qF -- "$1" <<<"$out"; }
lacks() { ! has "$1"; }
has_call() { grep -qF -- "$1" <<<"$calls"; }
no_call() { ! grep -qF -- "$1" <<<"$calls"; }

# On a GNU-date host, a fake `date` that behaves like BSD's (macOS): it refuses -d, and answers the BSD forms the
# script and stamp() fall back to (-j -f <format> <value> +%s, and -u -r <epoch> <format>) by translating them to
# this host's date. On a BSD-date host every case already takes the fallback, so there is no shim and no extra case.
shim=""
if date -d @0 +%s >/dev/null 2>&1; then
  real_date=$(command -v date)
  shim="$work/bsd-date"
  mkdir "$shim"
  cat >"$shim/date" <<SHIM
#!/usr/bin/env bash
for arg in "\$@"; do
  if [ "\$arg" = -d ]; then echo "date: illegal option -- d" >&2; exit 1; fi
done
if [ "\$1" = -u ] && [ "\$2" = -r ]; then exec "$real_date" -u -d "@\$3" "\$4"; fi
if [ "\$1" = -j ] && [ "\$2" = -f ]; then exec "$real_date" -d "\$4" "\$5"; fi
exec "$real_date" "\$@"
SHIM
  chmod +x "$shim/date"
fi

new_case
container yes tc-old mongo:6 45
run
expect "an old labelled container: exit 0" test "$status" = 0
expect "an old labelled container: one line with its name, image and age" has "removed tc-old mongo:6 45m old"
expect "an old labelled container: docker rm -f on it" has_call "docker rm -f tc-old"
expect "an old labelled container: asks docker only for the Testcontainers label" \
  has_call "ps -a --filter label=org.testcontainers.session-id"
expect "an old labelled container: lists every state, not only running" has_call "ps -a "

new_case
container yes tc-young mongo:6 5
run
expect "a young labelled container: exit 0" test "$status" = 0
expect "a young labelled container: nothing to remove" test "$out" = "nothing to remove"
expect "a young labelled container: no docker rm" no_call "docker rm"

new_case
container no tc-plain mongo:6 120
run
expect "a container without the label: kept whatever its age, nothing to remove" test "$out" = "nothing to remove"
expect "a container without the label: no docker rm" no_call "docker rm"

new_case
container yes tc-old mongo:6 45
container yes tc-young rabbitmq:3 5
container no tc-plain mongo:6 120
run
expect "a mixed list: removes the old labelled container" has_call "docker rm -f tc-old"
expect "a mixed list: keeps the young labelled container" no_call "docker rm -f tc-young"
expect "a mixed list: keeps the container without the label" no_call "docker rm -f tc-plain"
expect "a mixed list: prints one removed line in all" test "$(grep -c '^removed ' <<<"$out")" = 1
expect "a mixed list: no nothing-to-remove line" lacks "nothing to remove"

new_case
run
expect "no containers: exit 0" test "$status" = 0
expect "no containers: nothing to remove" test "$out" = "nothing to remove"
expect "no containers: no docker rm" no_call "docker rm"

new_case
container yes tc-45 mongo:6 45
container yes tc-70 mongo:6 70
run 60
expect "the minutes argument: keeps a container younger than it" no_call "docker rm -f tc-45"
expect "the minutes argument: removes one older than it" has_call "docker rm -f tc-70"

# Where date is BSD's (macOS), which has no -d: stamp() and the script must still read the age.
if [ -n "$shim" ]; then
  new_case
  case_path="$shim:$PATH"
  printf 'yes|tc-old|mongo:6|%s\n' "$(PATH="$shim:$PATH" stamp 45)" >>"$fx/containers"
  run
  case_path=
  expect "BSD date: an old labelled container: exit 0" test "$status" = 0
  expect "BSD date: an old labelled container: removed with its age" has "removed tc-old mongo:6 45m old"
  expect "BSD date: an old labelled container: no age warning" lacks "warning:"
fi

new_case
run soon
expect "a non-numeric argument: refused with exit 2" test "$status" = 2
expect "a non-numeric argument: prints the usage" has "usage: tools/dev/docker-clean.sh [minutes]"
expect "a non-numeric argument: no docker call" test -z "$calls"

new_case
FAKE_DOCKER_EXIT=1 run
expect "docker ps fails: non-zero exit" test "$status" != 0
expect "docker ps fails: an error line" has "error:"
expect "docker ps fails: no removed line" lacks "removed "

exit $((failures > 0))
