#!/usr/bin/env bash
# Tests tools/dev/wait-ci.sh with a stubbed gh (issue #377): silent on green, only the bad checks otherwise.
# Usage: tools/dev/wait-ci.test.sh   (from the repo root, or anywhere in the repo; exit 0 = pass)
# The case helpers from tools/ci/test-report.sh; TEST_REPORT_RAW keeps this script's own PASS lines and summary (#1079).
export TEST_REPORT_RAW=1
. "$(dirname "${BASH_SOURCE[0]}")/../ci/test-report.sh"
set -uo pipefail

cd "$(git -C "$(dirname "$0")" rev-parse --show-toplevel)" || exit 2
script=tools/dev/wait-ci.sh
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
failures=0

# Stub gh: --watch prints noise and exits non-zero (as gh does on a failed check); --json prints the fixture.
cat >"$tmp/gh" <<'EOF'
#!/usr/bin/env bash
echo "$*" >>"$STUB_LOG"
if [[ " $* " == *" --watch "* ]]; then
  echo "NOISE a green row that must not be printed"
  exit 1
fi
# A "$STUB_CHECKS.none" file makes the first --json read fail the way real gh does before any
# check is registered (seen with gh 2.103.3 right after a push): message on stderr, exit 1.
if [ -f "$STUB_CHECKS.none" ]; then
  rm "$STUB_CHECKS.none"
  echo "no checks reported on the 'feature/42-x' branch" >&2
  exit 1
fi
# A "$STUB_CHECKS.error" file makes every --json read fail with another gh error.
if [ -f "$STUB_CHECKS.error" ]; then
  echo "HTTP 502: 502 Bad Gateway (https://api.github.com/graphql)" >&2
  exit 1
fi
# A "$STUB_CHECKS.first" file is printed once, by the first --json read (checks not registered yet).
if [ -f "$STUB_CHECKS.first" ]; then
  cat "$STUB_CHECKS.first"
  rm "$STUB_CHECKS.first"
  exit 0
fi
cat "$STUB_CHECKS"
EOF
chmod +x "$tmp/gh"

# Stub jq that fails the way a missing jq does (exit 127); a case puts it first on PATH via RUN_PATH.
mkdir "$tmp/nojq"
printf '#!/usr/bin/env bash\nexit 127\n' >"$tmp/nojq/jq"
chmod +x "$tmp/nojq/jq"

# run <checks json> [pr args...]: runs the script against the stub, sets $out, $err and $code.
# The retry wait is cut to 0 seconds so the tests stay fast.
run() {
  printf '%s' "$1" >"$tmp/checks.json"
  : >"$tmp/log"
  out=$(PATH="${RUN_PATH:-$PATH}" GH="$tmp/gh" STUB_CHECKS="$tmp/checks.json" STUB_LOG="$tmp/log" \
    WAIT_CI_TRIES=3 WAIT_CI_DELAY=0 "$script" "${2-42}" 2>"$tmp/err")
  code=$?
}

# test_report_captured: what a red case shows under its FAIL line; the shared expect calls this hook (#1079 review).
test_report_captured() {
  test_report_tail stdout "${out-}"
  test_report_tail stderr "$(cat "$tmp/err" 2>/dev/null)"
}

green='[{"name":"tdd-check","state":"SUCCESS","link":"https://example.test/1"},
        {"name":"docs","state":"SKIPPED","link":"https://example.test/2"}]'
red='[{"name":"tdd-check","state":"SUCCESS","link":"https://example.test/1"},
      {"name":"security","state":"FAILURE","link":"https://example.test/2"},
      {"name":"CI","state":"PENDING","link":"https://example.test/3"}]'

run "$green"
[ "$out" = "all checks green" ] && [ "$code" -eq 0 ]
# The status of the test above is what the case checks, as on every other expect line.
# shellcheck disable=SC2319
expect "all green: prints 'all checks green' and exits 0" [ "$?" -eq 0 ]
grep -q -- "--watch" "$tmp/log" && grep -q -- "-R EDB-Sport/fitlife" "$tmp/log"; expect "all green: waits with --watch and passes -R" [ "$?" -eq 0 ]
case $out in *NOISE*) false ;; esac; expect "all green: the --watch output is discarded" [ "$?" -eq 0 ]

run "$red"
[ "$out" = "$(printf 'security FAILURE https://example.test/2\nCI PENDING https://example.test/3')" ] && [ "$code" -ne 0 ]
expect "red: prints only the non-SUCCESS/SKIPPED checks (name, state, link) and exits non-zero" [ "$?" -eq 0 ]
case $out in *tdd-check*) false ;; *) true ;; esac; expect "red: a green check is not printed" [ "$?" -eq 0 ]

run '[]'
[ "$code" -ne 0 ] && [ "$out" != "all checks green" ]; expect "no checks reported: never a false green" [ "$?" -eq 0 ]

run "$green" ""
[ "$code" -eq 2 ]; expect "no PR number: usage error, exit 2" [ "$?" -eq 0 ]

RUN_PATH="$tmp/nojq:$PATH" run "$red"
[ "$code" -eq 2 ] && [ "$out" != "all checks green" ]; expect "jq missing or failing: exit 2, never a false green" [ "$?" -eq 0 ]

printf '[]' >"$tmp/checks.json.first"
run "$green"
[ "$out" = "all checks green" ] && [ "$code" -eq 0 ]
expect "no checks yet (right after a push): waits and reads again" [ "$?" -eq 0 ]

: >"$tmp/checks.json.none"
run "$green"
[ "$out" = "all checks green" ] && [ "$code" -eq 0 ]
expect "no checks yet, as real gh reports it (exit 1, 'no checks reported'): waits and reads again" [ "$?" -eq 0 ]

# #633: the first --watch ran before any check was registered, so it returned at once; the next read shows queued checks.
printf '[{"name":"tdd-check","state":"QUEUED","link":"https://example.test/1"}]' >"$tmp/checks.json.first"
run "$green"
[ "$out" = "all checks green" ] && [ "$code" -eq 0 ] && [ "$(grep -c -- --watch "$tmp/log")" -eq 2 ]
expect "queued checks (watch returned before they were registered): watches again, then judges" [ "$?" -eq 0 ]

printf '[{"name":"CI","state":"IN_PROGRESS","link":"https://example.test/3"}]' >"$tmp/checks.json.first"
run "$red"
case $out in *IN_PROGRESS*) false ;; *) true ;; esac; expect "a check in progress on an early read is not printed as a result" [ "$?" -eq 0 ]

: >"$tmp/checks.json.error"
run "$green"
rm "$tmp/checks.json.error"
[ "$code" -eq 2 ] && [ "$out" != "all checks green" ] && [ "$(grep -c -- --json "$tmp/log")" -eq 1 ]
expect "another gh read error: exit 2 at once, no retry" [ "$?" -eq 0 ]

if [ "$failures" -eq 0 ]; then echo "All wait-ci checks passed."; else echo "$failures check(s) failed."; fi
exit $((failures > 0))
