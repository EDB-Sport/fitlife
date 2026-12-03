#!/usr/bin/env bash
# Tests for tools/ci/delivered-revision.sh (issue #1263): the commit a service's :develop image was built from,
# read from its org.opencontainers.image.revision label. develop-plan.sh relies on one promise: when the image
# doesn't exist, can't be read or has no label, the script prints nothing and exits 0, so the service is planned.
# A fake docker first on PATH stands in for Docker Hub: no network and no real Docker.
# Needs jq (the script pipes docker's output through it).
# Usage: tools/ci/delivered-revision.test.sh   (exit code 0 = every case passes)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
script="$here/delivered-revision.sh"
failures=0
tmp_root=$(mktemp -d)
trap 'rm -rf "$tmp_root"' EXIT

# fake_docker <stdout> [<exit code>]: puts a docker script in $tmp_root/bin that prints <stdout> and exits with
# <exit code>. The script asks it for buildx imagetools inspect; the fake ignores the arguments.
fake_docker() {
  mkdir -p "$tmp_root/bin"
  {
    echo '#!/usr/bin/env bash'
    echo "cat '$tmp_root/stdout'"
    echo "exit ${2:-0}"
  } > "$tmp_root/bin/docker"
  chmod +x "$tmp_root/bin/docker"
  printf '%s' "$1" > "$tmp_root/stdout"
}

# run: runs the script with the fake docker first on PATH; its output in $out (stderr too: it must print nothing),
# its exit code in $status
run() {
  out=$(PATH="$tmp_root/bin:$PATH" "$script" example/bookingservice 2>&1)
  status=$?
}

# check <description> <expected output>: the script exited 0 and printed exactly <expected output>
check() {
  if [ "$status" -eq 0 ] && [ "$out" = "$2" ]; then
    pass "$1"
  else
    fail "$1: expected exit 0 and output '$2', got exit $status"
    test_report_tail got "$out"
  fi
}

fake_docker '{"config":{"Labels":{"org.opencontainers.image.revision":"abc123"}}}'
run
check "the revision label's value is printed" "abc123"

fake_docker '{"config":{"Labels":{"org.opencontainers.image.source":"https://example.invalid/fitlife"}}}'
run
check "an image without the revision label prints nothing" ""

fake_docker '{"config":{}}'
run
check "an image without config.Labels prints nothing" ""

fake_docker '{"architecture":"amd64","os":"linux"}'
run
check "an image without config prints nothing" ""

fake_docker "" 1
run
check "an image docker can't inspect prints nothing" ""

fake_docker "Error response from daemon: manifest unknown" 1
run
check "docker's error text is not printed" ""

fake_docker "not JSON at all"
run
check "text that isn't JSON prints nothing" ""

echo
if [ "$failures" -eq 0 ]; then echo "delivered-revision.sh works."; else echo "$failures check(s) failed."; fi
exit "$failures"
