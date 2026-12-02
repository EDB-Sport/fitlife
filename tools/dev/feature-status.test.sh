#!/usr/bin/env bash
# Tests tools/dev/feature-status.sh with a stubbed gh (issue #723): it writes status/features.json with each
# milestone's title, its open and closed issue counts and its open issues (number and title); it finds gh as
# `gh` or `gh.exe`; and it fails with a usage line when gh (or jq) is missing.
# Run: tools/dev/feature-status.test.sh   (from the repo root, or anywhere in the repo; exit 0 = pass)
# The case helpers from tools/ci/test-report.sh; TEST_REPORT_RAW keeps this script's own PASS lines and summary (#1079).
export TEST_REPORT_RAW=1
. "$(dirname "${BASH_SOURCE[0]}")/../ci/test-report.sh"
set -uo pipefail

cd "$(git -C "$(dirname "$0")" rev-parse --show-toplevel)" || exit 2
script=tools/dev/feature-status.sh
# The real path: macOS's temp folder is a symlink, and the script names its output by the repo's real root (#830).
tmp=$(cd "$(mktemp -d)" && pwd -P) || exit 2
trap 'rm -rf "$tmp"' EXIT
failures=0

[ -f "$script" ] || { echo "FAIL $script is missing"; exit 1; }

# M1 has two open issues, M2 none, M3 one; #13 has no milestone: it belongs to the "Uden milestone" entry only (#821).
cat >"$tmp/milestones.json" <<'JSON'
[
  {"title": "M1", "open_issues": 2, "closed_issues": 3},
  {"title": "M2", "open_issues": 0, "closed_issues": 1},
  {"title": "M3", "open_issues": 1, "closed_issues": 0}
]
JSON
cat >"$tmp/issues.json" <<'JSON'
[
  {"number": 10, "title": "Ten", "milestone": {"title": "M1"}},
  {"number": 11, "title": "Eleven", "milestone": {"title": "M1"}},
  {"number": 12, "title": "Twelve", "milestone": {"title": "M3"}},
  {"number": 13, "title": "No milestone", "milestone": null}
]
JSON

# Stub gh: logs every call and answers the two calls from the fixtures.
cat >"$tmp/gh" <<'EOF'
#!/usr/bin/env bash
echo "$*" >>"$STUB_LOG"
case " $* " in
  *" api "*"milestones"*) cat "$STUB_MILESTONES" ;;
  *" issue list "*) cat "$STUB_ISSUES" ;;
  *) echo "unexpected gh call: $*" >&2; exit 1 ;;
esac
EOF
chmod +x "$tmp/gh"

# The script runs in a temp git repo of its own, so the default output is that repo's status/features.json and
# the root is found from the script's folder, not from where it was called.
mkdir -p "$tmp/repo/tools/dev"
git -C "$tmp/repo" init --quiet
cp "$script" "$tmp/repo/tools/dev/feature-status.sh"
out_file=$tmp/repo/status/features.json

# gh is found as `gh`, then `gh.exe`; a PATH with only the stub and the commands the script needs makes sure
# the real gh, a real gh.exe or a GITHUB_TOKEN cannot answer.
mkdir "$tmp/bin" "$tmp/bin-no-jq" "$tmp/with-gh" "$tmp/with-gh-exe"
for cmd in bash cat dirname git jq mkdir mktemp mv rm; do
  path=$(command -v "$cmd") || { echo "FAIL $cmd is not on PATH, the stub PATH cannot be built"; exit 1; }
  ln -s "$path" "$tmp/bin/$cmd"
  [ "$cmd" = jq ] || ln -s "$path" "$tmp/bin-no-jq/$cmd"
done
cp "$tmp/gh" "$tmp/with-gh/gh"
cp "$tmp/gh" "$tmp/with-gh-exe/gh.exe"

# run <script> [args...]: runs the script with $run_path as its PATH and the stub's fixtures; sets $code, $out, $err.
run() {
  : >"$tmp/log"
  PATH="$run_path" STUB_LOG="$tmp/log" STUB_MILESTONES="$tmp/milestones.json" STUB_ISSUES="$tmp/issues.json" \
    bash "$@" >"$tmp/out" 2>"$tmp/err"
  code=$?
  out=$(cat "$tmp/out")
  err=$(cat "$tmp/err")
}

# test_report_captured: what a red case shows under its FAIL line; the shared expect calls this hook (#1079 review).
test_report_captured() {
  test_report_tail stdout "${out-}"
  test_report_tail stderr "${err-}"
  test_report_tail "gh calls" "$(cat "$tmp/log" 2>/dev/null)"
}

# json <jq filter>: that value from the file the script wrote.
json() { jq -r "$1" "$out_file"; }

run_path=$tmp/with-gh:$tmp/bin
run "$tmp/repo/tools/dev/feature-status.sh"
expect "finds gh on PATH, writes the file and exits 0" [ "$code" = 0 ]
expect "the default output is the repo's status/features.json" test -f "$out_file"
expect "names the file it wrote" [ "$out" = "wrote $out_file" ]
expect "one entry per milestone, in gh's order, and one for the rest" \
  [ "$(json '[.milestones[].title] | join(",")')" = "M1,M2,M3,Uden milestone" ]
expect "the first milestone's title" [ "$(json '.milestones[0].title')" = "M1" ]
expect "its open count" [ "$(json '.milestones[0].open')" = 2 ]
expect "its closed count" [ "$(json '.milestones[0].closed')" = 3 ]
expect "its open issue numbers, in order" [ "$(json '[.milestones[0].issues[].number] | join(",")')" = "10,11" ]
expect "its open issue titles" [ "$(json '[.milestones[0].issues[].title] | join(",")')" = "Ten,Eleven" ]
expect "a milestone without open issues has an empty list" [ "$(json '.milestones[1].issues | length')" = 0 ]
expect "an open issue without a milestone is in no milestone" \
  [ "$(json '[.milestones[:3][].issues[].number] | join(",")')" = "10,11,12" ]
expect "the last entry counts the open issues without a milestone" [ "$(json '.milestones[-1].open')" = 1 ]
expect "it counts no closed issues" [ "$(json '.milestones[-1].closed')" = 0 ]
expect "it lists their numbers and titles" \
  [ "$(json '[.milestones[-1].issues[] | "\(.number) \(.title)"] | join(",")')" = "13 No milestone" ]
grep -q -- 'api repos/EDB-Sport/fitlife/milestones' "$tmp/log"
expect "reads the milestones through gh api" [ "$?" -eq 0 ]
grep -q -- 'issue list -R EDB-Sport/fitlife --state open' "$tmp/log"
expect "lists the open issues of the repo with their milestone" [ "$?" -eq 0 ]

# Every open issue has a milestone: no "Uden milestone" entry (#821).
cp "$tmp/issues.json" "$tmp/issues.all.json"
jq '[.[] | select(.milestone != null)]' "$tmp/issues.all.json" >"$tmp/issues.json"
run "$tmp/repo/tools/dev/feature-status.sh"
expect "no open issue without a milestone: only the milestones" [ "$(json '[.milestones[].title] | join(",")')" = "M1,M2,M3" ]
cp "$tmp/issues.all.json" "$tmp/issues.json"

# No gh, only gh.exe: the fallback runs and writes the file.
rm -f "$out_file"
run_path=$tmp/with-gh-exe:$tmp/bin
run "$tmp/repo/tools/dev/feature-status.sh"
expect "no gh, only gh.exe: falls back to gh.exe and exits 0" [ "$code" = 0 ]
expect "the gh.exe run wrote the file" test -f "$out_file"

# No gh at all: a usage line, and nothing is written.
rm -f "$out_file"
run_path=$tmp/bin
run "$tmp/repo/tools/dev/feature-status.sh"
expect "no gh: exits 2" [ "$code" = 2 ]
printf '%s\n' "$err" | grep -q "usage"
expect "no gh: a usage line on stderr" [ "$?" -eq 0 ]
expect "no gh: no file is written" test ! -e "$out_file"

# No jq: a usage line, and nothing is written.
run_path=$tmp/with-gh:$tmp/bin-no-jq
run "$tmp/repo/tools/dev/feature-status.sh"
expect "no jq: exits 2" [ "$code" = 2 ]
printf '%s\n' "$err" | grep -q "usage"
expect "no jq: a usage line on stderr" [ "$?" -eq 0 ]
expect "no jq: no file is written" test ! -e "$out_file"

# The generated file is never committed.
git check-ignore -q status/features.json
expect "status/ is in .gitignore, so the generated file is never committed" [ "$?" -eq 0 ]

if [ "$failures" -eq 0 ]; then echo "All feature-status checks passed."; else echo "$failures check(s) failed."; fi
exit $((failures > 0))
