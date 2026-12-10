#!/usr/bin/env bash
# Tests tools/dev/board.sh with a stubbed gh (issue #691): moves an issue's card to a column on the FitLife board.
# Usage: tools/dev/board.test.sh   (from the repo root, or anywhere in the repo; exit 0 = pass)
# The case helpers from tools/ci/test-report.sh; TEST_REPORT_RAW keeps this script's own PASS lines and summary (#1079).
export TEST_REPORT_RAW=1
. "$(dirname "${BASH_SOURCE[0]}")/../ci/test-report.sh"
set -uo pipefail

cd "$(git -C "$(dirname "$0")" rev-parse --show-toplevel)" || exit 2
script=tools/dev/board.sh
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
failures=0

# Stub gh: logs every call; `api graphql` prints the card id only when STUB_ON_BOARD is set (gh's --jq does that filtering
# in the real CLI); `project item-add` prints a new card id; `project item-edit` exits with STUB_EDIT_EXIT (default 0).
cat >"$tmp/gh" <<'EOF'
#!/usr/bin/env bash
echo "$*" >>"$STUB_LOG"
case "$1 $2" in
  "api graphql")
    if [ -n "${STUB_GRAPHQL_FAIL:-}" ]; then
      echo "HTTP 502: 502 Bad Gateway (https://api.github.com/graphql)" >&2
      exit 1
    fi
    if [ -n "${STUB_ON_BOARD:-}" ]; then echo "ITEM-OLD"; fi
    ;;
  "project item-add")
    echo "ITEM-NEW"
    ;;
  "project item-edit")
    exit "${STUB_EDIT_EXIT:-0}"
    ;;
  *)
    echo "unexpected gh call: $*" >&2
    exit 9
    ;;
esac
EOF
chmod +x "$tmp/gh"

# run [args...]: runs the script against the stub with the current environment; sets $out, $err, $code and $log.
run() {
  : >"$tmp/log"
  out=$(GH="$tmp/gh" STUB_LOG="$tmp/log" "$script" "$@" 2>"$tmp/err")
  code=$?
  err=$(cat "$tmp/err")
  log=$(cat "$tmp/log")
}

# test_report_captured: what a red case shows under its FAIL line; the shared expect calls this hook (#1079 review).
test_report_captured() {
  test_report_tail stdout "${out-}"
  test_report_tail stderr "${err-}"
  test_report_tail "gh calls" "${log-}"
}

# Moves to each column: the option id for the column reaches item-edit, and the output names the issue and column.
for pair in "To Do:19acc3ab" "In Progress:1301f667" "Review:c569c303"; do
  column=${pair%%:*}
  option=${pair#*:}
  STUB_ON_BOARD=1 run 42 "$column"
  [ "$code" -eq 0 ] && [ "$out" = "#42 -> $column" ] &&
    printf '%s\n' "$log" | grep -q -- "project item-edit --id ITEM-OLD .*--single-select-option-id $option"
  expect "moves #42 to '$column' (option $option) and exits 0" [ "$?" -eq 0 ]
done

# The card is found through the issue: an issue already on the board is not added again.
STUB_ON_BOARD=1 run 42 "Review"
! printf '%s\n' "$log" | grep -q "project item-add"
expect "a card already on the board is not added again" [ "$?" -eq 0 ]

# An issue not on the board is added first, then moved using the new card id.
run 43 "In Progress"
[ "$code" -eq 0 ] && printf '%s\n' "$log" | grep -q "project item-add 7 --owner EDB-Sport --url https://github.com/EDB-Sport/fitlife/issues/43" &&
  printf '%s\n' "$log" | grep -q "project item-edit --id ITEM-NEW .*--single-select-option-id 1301f667"
expect "an issue not on the board is added, then moved (exit 0)" [ "$?" -eq 0 ]

# An unknown column fails with a usage line, and gh is never called to change anything.
run 42 "Doing"
[ "$code" -eq 2 ] && printf '%s\n' "$err" | grep -q "unknown status: Doing" && ! printf '%s\n' "$log" | grep -q "item-edit"
expect "an unknown column: usage line on stderr, exit 2, no change" [ "$?" -eq 0 ]

# Done is left to the board's automation.
run 42 "Done"
[ "$code" -eq 2 ] && printf '%s\n' "$err" | grep -q "board's automation" && ! printf '%s\n' "$log" | grep -q "item-edit"
expect "'Done' is refused (the automation sets it), exit 2, no change" [ "$?" -eq 0 ]

# Missing arguments print the usage line.
run 42
[ "$code" -ne 0 ] && printf '%s\n' "$err" | grep -q "usage"
expect "a missing column: usage line, non-zero exit" [ "$?" -eq 0 ]

# A failing gh call fails the script.
STUB_GRAPHQL_FAIL=1 run 42 "To Do"
[ "$code" -ne 0 ] && ! printf '%s\n' "$log" | grep -q "item-edit"
expect "a failing gh lookup fails the script, no change made" [ "$?" -eq 0 ]

STUB_ON_BOARD=1 STUB_EDIT_EXIT=1 run 42 "To Do"
[ "$code" -ne 0 ] && [ "$out" != "#42 -> To Do" ]
expect "a failing gh item-edit fails the script, and nothing is printed as done" [ "$?" -eq 0 ]

if [ "$failures" -eq 0 ]; then echo "All board checks passed."; else echo "$failures check(s) failed."; fi
exit $((failures > 0))
