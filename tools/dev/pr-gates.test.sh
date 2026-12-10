#!/usr/bin/env bash
# Tests tools/dev/pr-gates.sh with fixture JSON (issue #692), so no network is needed.
# Run: tools/dev/pr-gates.test.sh   (from the repo root, or anywhere in the repo; exit 0 = pass)
#
# Graph: #10 <- #11 <- #12, #10 <- #13, #11 <- #14 (and #14 also names #10: counted once).
# #20 <- #21 only through a "Depends on" line outside "## Start when": not an edge.
# #11's acceptance criteria name #99 outside "## Start when": not an edge either.
# PR 100 closes #10 -> gates 4. PR 101 closes #11 -> gates 2. PR 102 closes #20 -> gates 0.
# PR 104 closes #99 -> gates 0.
# The case helpers from tools/ci/test-report.sh; TEST_REPORT_RAW keeps this script's own PASS lines and summary (#1079).
export TEST_REPORT_RAW=1
. "$(dirname "${BASH_SOURCE[0]}")/../ci/test-report.sh"
set -uo pipefail

cd "$(git -C "$(dirname "$0")" rev-parse --show-toplevel)" || exit 2
script=tools/dev/pr-gates.sh
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
failures=0

[ -f "$script" ] || { echo "FAIL $script is missing"; exit 1; }

cat >"$tmp/issues.json" <<'JSON'
[
  {"number": 10, "body": "## Goal\r\nx\r\n"},
  {"number": 11, "body": "## Start when\r\n- #10 is closed.\r\n\r\n## Acceptance criteria\r\n- [ ] see #99\r\n"},
  {"number": 12, "body": "## Start when\n- #11 is closed.\n"},
  {"number": 13, "body": "## Start when\n- #10 is closed.\n"},
  {"number": 14, "body": "## Start when\n- #11 and #10 are closed.\n"},
  {"number": 20, "body": "## Goal\nx\n"},
  {"number": 21, "body": "## Reference\nDepends on #20\n"},
  {"number": 22, "body": null}
]
JSON
cat >"$tmp/prs.json" <<'JSON'
[
  {"number": 101, "title": "Eleven", "closingIssuesReferences": [{"number": 11}]},
  {"number": 102, "title": "Twenty", "closingIssuesReferences": [{"number": 20}]},
  {"number": 100, "title": "Ten", "closingIssuesReferences": [{"number": 10}]},
  {"number": 103, "title": "No issue", "closingIssuesReferences": []},
  {"number": 104, "title": "Ninety-nine", "closingIssuesReferences": [{"number": 99}]}
]
JSON

# field <pr> <column>: the column of that PR's output line
field() { awk -F'\t' -v pr="$1" -v col="$2" '$1 == pr { print $col }' <<<"$out"; }

# test_report_captured: what a red case shows under its FAIL line; the shared expect calls this hook (#1079 review).
test_report_captured() {
  test_report_tail stdout "${out-}"
  test_report_tail "gh calls" "$(cat "$tmp/log" 2>/dev/null)"
}

out=$(PR_GATES_ISSUES="$tmp/issues.json" PR_GATES_PRS="$tmp/prs.json" bash "$script")
status=$?
expect "exits 0" [ "$status" = 0 ]

expect "PR 100 gates 4: transitive over #12, #13 and #14, with #14's second #10 counted once" [ "$(field 100 2)" = 4 ]
expect "PR 101 gates 2 (#12 and #14)" [ "$(field 101 2)" = 2 ]
expect "PR 102 gates 0: 'Depends on' outside '## Start when' is not an edge" [ "$(field 102 2)" = 0 ]
expect "PR 103 with no closing issue gates 0" [ "$(field 103 2)" = 0 ]
expect "PR 104 gates 0: a #n under another heading is not an edge" [ "$(field 104 2)" = 0 ]
expect "highest N first, then PR number" [ "$(cut -f1 <<<"$out" | paste -sd ' ' -)" = "100 101 102 103 104" ]
expect "the closes column names each issue as #n" [ "$(field 100 3)" = "#10" ]
expect "the title column" [ "$(field 100 4)" = "Ten" ]

# gh is found as `gh`, then `gh.exe`; the repo is hard-coded. A PATH with only the stub and the
# commands the script needs makes sure the real gh, a real gh.exe or a GITHUB_TOKEN cannot answer.
mkdir "$tmp/bin" "$tmp/with-gh" "$tmp/with-gh-exe"
for cmd in bash cat cp jq awk sort mktemp rm; do
  path=$(command -v "$cmd") || { echo "FAIL $cmd is not on PATH, the stub PATH cannot be built"; exit 1; }
  ln -s "$path" "$tmp/bin/$cmd"
done
cat >"$tmp/stub-gh" <<'EOF'
#!/usr/bin/env bash
echo "$*" >>"$STUB_LOG"
case " $* " in
  *" issue list "*) cat "$STUB_ISSUES" ;;
  *" pr list "*) cat "$STUB_PRS" ;;
  *) echo "unexpected gh call: $*" >&2; exit 1 ;;
esac
EOF
chmod +x "$tmp/stub-gh"
cp "$tmp/stub-gh" "$tmp/with-gh/gh"
cp "$tmp/stub-gh" "$tmp/with-gh-exe/gh.exe"

# used_gh: the run exited 0, read the fixtures through the stub, and made the two calls with -R EDB-Sport/fitlife
used_gh() {
  [ "$status" -eq 0 ] && [ "$(field 100 2)" = 4 ] \
    && [ "$(wc -l <"$tmp/log")" -eq 2 ] \
    && [ "$(grep -c -- 'issue list' "$tmp/log")" -eq 1 ] \
    && [ "$(grep -c -- 'pr list' "$tmp/log")" -eq 1 ] \
    && [ "$(grep -vc -- '-R EDB-Sport/fitlife' "$tmp/log")" -eq 0 ]
}

: >"$tmp/log"
out=$(PATH="$tmp/with-gh:$tmp/bin" STUB_LOG="$tmp/log" STUB_ISSUES="$tmp/issues.json" STUB_PRS="$tmp/prs.json" bash "$script")
status=$?
used_gh
expect "no fixture flags: finds gh on PATH, two calls with -R EDB-Sport/fitlife" [ "$?" = 0 ]

: >"$tmp/log"
out=$(PATH="$tmp/with-gh-exe:$tmp/bin" STUB_LOG="$tmp/log" STUB_ISSUES="$tmp/issues.json" STUB_PRS="$tmp/prs.json" bash "$script")
status=$?
used_gh
expect "no gh, only gh.exe: falls back to gh.exe" [ "$?" = 0 ]

if [ "$failures" -eq 0 ]; then echo "All pr-gates checks passed."; else echo "$failures check(s) failed."; fi
exit $((failures > 0))
