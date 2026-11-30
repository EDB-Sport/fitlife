#!/usr/bin/env bash
# Tests tools/dev/feature-status.sh with a stubbed gh (issue #723): it writes status/features.json with each
# milestone's title, its open and closed issue counts and its open issues (number and title); it finds gh as
# `gh` or `gh.exe`; and it fails with a usage line when gh (or jq) is missing.
# Run: tools/dev/feature-status.test.sh   (from the repo root, or anywhere in the repo; exit 0 = pass)
set -uo pipefail

cd "$(git -C "$(dirname "$0")" rev-parse --show-toplevel)" || exit 2
script=tools/dev/feature-status.sh
# The real path: macOS's temp folder is a symlink, and the script names its output by the repo's real root (#830).
tmp=$(cd "$(mktemp -d)" && pwd -P) || exit 2
trap 'rm -rf "$tmp"' EXIT
failures=0

expect_eq() { # expect_eq <label> <expected> <actual>
  if [ "$2" = "$3" ]; then
    echo "PASS  $1"
  else
    echo "FAIL  $1"
    echo "      expected: $2"
    echo "      got:      $3"
    failures=$((failures + 1))
  fi
}

expect() { # expect <label> <condition exit status>
  if [ "$2" -eq 0 ]; then
    echo "PASS  $1"
  else
    echo "FAIL  $1"
    echo "      stdout: ${out:-}"
    echo "      stderr: ${err:-}"
    echo "      gh calls: $(cat "$tmp/log" 2>/dev/null || true)"
    failures=$((failures + 1))
  fi
}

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

# json <jq filter>: that value from the file the script wrote.
json() { jq -r "$1" "$out_file"; }

run_path=$tmp/with-gh:$tmp/bin
run "$tmp/repo/tools/dev/feature-status.sh"
expect_eq "finds gh on PATH, writes the file and exits 0" 0 "$code"
expect "the default output is the repo's status/features.json" "$([ -f "$out_file" ] && echo 0 || echo 1)"
expect_eq "names the file it wrote" "wrote $out_file" "$out"
expect_eq "one entry per milestone, in gh's order, and one for the rest" "M1,M2,M3,Uden milestone" \
  "$(json '[.milestones[].title] | join(",")')"
expect_eq "the first milestone's title" "M1" "$(json '.milestones[0].title')"
expect_eq "its open count" 2 "$(json '.milestones[0].open')"
expect_eq "its closed count" 3 "$(json '.milestones[0].closed')"
expect_eq "its open issue numbers, in order" "10,11" "$(json '[.milestones[0].issues[].number] | join(",")')"
expect_eq "its open issue titles" "Ten,Eleven" "$(json '[.milestones[0].issues[].title] | join(",")')"
expect_eq "a milestone without open issues has an empty list" 0 "$(json '.milestones[1].issues | length')"
expect_eq "an open issue without a milestone is in no milestone" "10,11,12" \
  "$(json '[.milestones[:3][].issues[].number] | join(",")')"
expect_eq "the last entry counts the open issues without a milestone" 1 "$(json '.milestones[-1].open')"
expect_eq "it counts no closed issues" 0 "$(json '.milestones[-1].closed')"
expect_eq "it lists their numbers and titles" "13 No milestone" \
  "$(json '[.milestones[-1].issues[] | "\(.number) \(.title)"] | join(",")')"
grep -q -- 'api repos/EDB-Sport/fitlife/milestones' "$tmp/log"
expect "reads the milestones through gh api" $?
grep -q -- 'issue list -R EDB-Sport/fitlife --state open' "$tmp/log"
expect "lists the open issues of the repo with their milestone" $?

# Every open issue has a milestone: no "Uden milestone" entry (#821).
cp "$tmp/issues.json" "$tmp/issues.all.json"
jq '[.[] | select(.milestone != null)]' "$tmp/issues.all.json" >"$tmp/issues.json"
run "$tmp/repo/tools/dev/feature-status.sh"
expect_eq "no open issue without a milestone: only the milestones" "M1,M2,M3" "$(json '[.milestones[].title] | join(",")')"
cp "$tmp/issues.all.json" "$tmp/issues.json"

# No gh, only gh.exe: the fallback runs and writes the file.
rm -f "$out_file"
run_path=$tmp/with-gh-exe:$tmp/bin
run "$tmp/repo/tools/dev/feature-status.sh"
expect_eq "no gh, only gh.exe: falls back to gh.exe and exits 0" 0 "$code"
expect "the gh.exe run wrote the file" "$([ -f "$out_file" ] && echo 0 || echo 1)"

# No gh at all: a usage line, and nothing is written.
rm -f "$out_file"
run_path=$tmp/bin
run "$tmp/repo/tools/dev/feature-status.sh"
expect_eq "no gh: exits 2" 2 "$code"
printf '%s\n' "$err" | grep -q "usage"
expect "no gh: a usage line on stderr" $?
expect "no gh: no file is written" "$([ ! -e "$out_file" ] && echo 0 || echo 1)"

# No jq: a usage line, and nothing is written.
run_path=$tmp/with-gh:$tmp/bin-no-jq
run "$tmp/repo/tools/dev/feature-status.sh"
expect_eq "no jq: exits 2" 2 "$code"
printf '%s\n' "$err" | grep -q "usage"
expect "no jq: a usage line on stderr" $?
expect "no jq: no file is written" "$([ ! -e "$out_file" ] && echo 0 || echo 1)"

# The generated file is never committed.
git check-ignore -q status/features.json
expect "status/ is in .gitignore, so the generated file is never committed" $?

if [ "$failures" -eq 0 ]; then echo "All feature-status checks passed."; else echo "$failures check(s) failed."; fi
exit $((failures > 0))
