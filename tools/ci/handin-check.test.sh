#!/usr/bin/env bash
# Tests tools/ci/handin-check.sh (#707), the hand-in check that is run by hand before 18 December: the URL on the
# **Running:** line of README.md answers /health, and the tag v1.0.0 and the branch release/1.0.0 are on origin.
# Stub `curl` and `git` commands answer from a fixture world and log their calls, so no network and no remote are needed:
# the web lists the URLs that answer with their HTTP status, origin lists its refs, and the README is a fixture with
# other URLs around its Running line. The last cases read the script's header, the workflows and the real README.md.
# Usage: tools/ci/handin-check.test.sh   (exit code 0 = every case passes)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

here=$(cd "$(dirname "$0")" && pwd)
repo=$(cd "$here/../.." && pwd)
script="$here/handin-check.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
failures=0

# Stubs. curl answers like the real one for the https URL it is given: from $WEB ("<url> <HTTP status>" per line); a URL
# that is not listed does not resolve (exit 6), and a status of 400 or more is an error (exit 22) only with --fail. Like
# the real one it prints the progress meter to stderr unless --silent, the error text unless --silent without
# --show-error, and the body to stdout unless --output.
mkdir -p "$work/bin"
cat > "$work/bin/curl" <<'EOF'
#!/usr/bin/env bash
echo "curl $*" >> "$CALLS"
fail=0
silent=0
show_error=0
to_file=0
url=
while [ "$#" -gt 0 ]; do
  case $1 in
    --fail) fail=1 ;;
    --silent) silent=1 ;;
    --show-error) show_error=1 ;;
    --output | --max-time) [ "$1" = --output ] && to_file=1; shift ;;
    https://*) url=$1 ;;
  esac
  shift
done
code=
while read -r listed status; do
  [ "$listed" = "$url" ] && code=$status
done < "$WEB"
[ "$silent" = 1 ] || echo "  % Total    % Received % Xferd  Average Speed   Time" >&2
if [ -z "$code" ]; then
  { [ "$silent" = 0 ] || [ "$show_error" = 1 ]; } && echo "curl: (6) Could not resolve host: $url" >&2
  exit 6
fi
if [ "$fail" = 1 ] && [ "$code" -ge 400 ]; then
  { [ "$silent" = 0 ] || [ "$show_error" = 1 ]; } && echo "curl: (22) The requested URL returned error: $code" >&2
  exit 22
fi
[ "$to_file" = 1 ] || echo Healthy
exit 0
EOF
# git answers only `git ls-remote [--exit-code] <remote> <pattern>`, like the real one, from $REFS ("<sha> <ref>" per line):
# the remote must be origin (else exit 128, as when origin cannot be reached: ORIGIN_DOWN=1), a pattern matches a ref
# that equals it or ends with "/<pattern>", and no match is exit 2 only with --exit-code (else exit 0).
cat > "$work/bin/git" <<'EOF'
#!/usr/bin/env bash
echo "git $*" >> "$CALLS"
if [ "${1:-}" != ls-remote ]; then
  echo "stub git: only ls-remote is stubbed, got: $*" >&2
  exit 99
fi
shift
exit_code=0
remote=
pattern=
for arg; do
  case $arg in
    --exit-code) exit_code=1 ;;
    -*) ;;
    *) if [ -z "$remote" ]; then remote=$arg; else pattern=$arg; fi ;;
  esac
done
if [ "$remote" != origin ] || [ -n "${ORIGIN_DOWN:-}" ]; then
  echo "fatal: unable to access '$remote': Could not resolve host" >&2
  exit 128
fi
found=0
while read -r sha ref; do
  case $ref in
    "$pattern" | */"$pattern") printf '%s\t%s\n' "$sha" "$ref"; found=1 ;;
  esac
done < "$REFS"
if [ "$found" = 0 ] && [ "$exit_code" = 1 ]; then
  exit 2
fi
exit 0
EOF
chmod +x "$work/bin/curl" "$work/bin/git"

# web <url> <status> ...: the URLs that answer, with their HTTP status (none: nothing answers)
web() {
  : > "$work/web"
  while [ "$#" -gt 0 ]; do
    echo "$1 $2" >> "$work/web"
    shift 2
  done
}
# refs <ref> ...: the refs origin has (none: an empty origin)
refs() {
  local ref
  : > "$work/refs"
  for ref in "$@"; do
    printf 'abc123\t%s\n' "$ref" >> "$work/refs"
  done
}
# readme <line>: the README the script reads, with a URL on a line before and one after the line given
readme() {
  printf '# FitLife Digital\n\nDocs: https://decoy.example/docs\n\n%s\n\nSource: https://source.example/repo\n' "$1" > "$work/README.md"
}
# run [args...]: the script against the stubs; sets $status, $out (stdout and stderr) and $calls
run() {
  : > "$work/calls"
  out=$(PATH="$work/bin:$PATH" CALLS="$work/calls" WEB="$work/web" REFS="$work/refs" "$script" "$@" 2>&1)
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
    test_report_tail out "$out"
    test_report_tail call "$calls"
    failures=$((failures + 1))
  fi
}
exit_is() { [ "$status" -eq "$1" ]; }
# counts <n> <m>: the output has n lines that start with ok and m that start with FAIL
counts() { [ "$(grep -c '^ok ' <<<"$out")" -eq "$1" ] && [ "$(grep -c '^FAIL ' <<<"$out")" -eq "$2" ]; }
# output_lines <n>: the output has n lines in all
output_lines() { [ "$(grep -c '' <<<"$out")" -eq "$1" ]; }
# asked <n>: the script ran n curl commands
asked() { [ "$(grep -c '^curl' <<<"$calls")" -eq "$1" ]; }

url=https://fixture.example
running="**Running:** $url (production on Azure Container Instances)"
web
refs

# 1. Everything is in order: the three checks, one ok line each.
readme "$running"
web "$url/health" 200
refs refs/tags/v1.0.0 refs/heads/release/1.0.0 refs/heads/develop refs/tags/v0.1.0 refs/tags/bookingservice/v0.1.0
run "$work/README.md"
check "everything in order: exit 0" exit_is 0
check "everything in order: one ok line for each of the three checks, no FAIL line" counts 3 0
check "everything in order: nothing else is printed" output_lines 3
check "it asks /health of the URL on the Running line, not of another URL in the README" \
  grep -qE "^curl .* $url/health\$" <<<"$calls"
check "it asks with a time limit, so a group that is down does not hang the check" grep -qF ' --max-time ' <<<"$calls"

# 2. The URL does not answer (the group is down): one FAIL line that says what to do, the other checks still run.
web
run "$work/README.md"
check "a URL that does not answer: exit 1" exit_is 1
check "a URL that does not answer: the FAIL line names the /health URL and says to start a deploy first" \
  grep -qE "^FAIL .*$url/health.*start a deploy first" <<<"$out"
check "a URL that does not answer: the tag and the branch are still checked" counts 2 1

# 3. The gateway answers but with an error.
web "$url/health" 503
run "$work/README.md"
check "a /health that answers 503: exit 1" exit_is 1
check "a /health that answers 503: a FAIL line for the URL, the tag and the branch are ok" counts 2 1
check "a /health that answers 503: curl's own error text is shown, so the reason is not lost" grep -qF 'curl: (22)' <<<"$out"

# 4. Only the Running line counts: the other URLs of the README answer, its own does not.
web https://decoy.example/health 200 https://source.example/health 200
run "$work/README.md"
check "a URL elsewhere in the README that answers does not stand in for the Running line's" exit_is 1

# 5. The URL on the Running line may be in a Markdown link.
readme "**Running:** [the PoC on Azure]($url) (production)"
web "$url/health" 200
run "$work/README.md"
check "a URL in a Markdown link on the Running line is read without the bracket and the parenthesis" exit_is 0
readme "**Running:** $url (see also https://decoy.example/docs)"
run "$work/README.md"
check "a Running line with two URLs: the first one is asked" exit_is 0

# 6. A Running line with no URL: nothing is asked, and the other URLs of the README are not tried instead.
readme '**Running:** not deployed yet'
web https://decoy.example/health 200 https://source.example/health 200
run "$work/README.md"
check "a Running line with no URL: exit 1" exit_is 1
check "a Running line with no URL: the FAIL line names the Running line" grep -qE '^FAIL .*\*\*Running:\*\*' <<<"$out"
check "a Running line with no URL: no URL is asked" asked 0
check "a Running line with no URL: the tag and the branch are still checked" counts 2 1

# 7. The tag and the branch, by their exact ref names.
readme "$running"
web "$url/health" 200
refs refs/heads/release/1.0.0
run "$work/README.md"
check "no v1.0.0 tag on origin: exit 1" exit_is 1
check "no v1.0.0 tag on origin: the FAIL line names the tag" grep -qE '^FAIL .*tag v1\.0\.0' <<<"$out"
check "no v1.0.0 tag on origin: the URL and the branch are still checked" counts 2 1

refs refs/tags/v1.0.0
run "$work/README.md"
check "no release/1.0.0 branch on origin: exit 1" exit_is 1
check "no release/1.0.0 branch on origin: the FAIL line names the branch" grep -qE '^FAIL .*branch release/1\.0\.0' <<<"$out"
check "no release/1.0.0 branch on origin: the URL and the tag are still checked" counts 2 1

refs refs/tags/bookingservice/v1.0.0 refs/heads/release/1.0.0
run "$work/README.md"
check "a service's tag of the same version (bookingservice/v1.0.0) is not the v1.0.0 tag" counts 2 1

refs refs/tags/v1.0.0 refs/heads/hotfix/release/1.0.0
run "$work/README.md"
check "a branch under another name (hotfix/release/1.0.0) is not the release/1.0.0 branch" counts 2 1

refs refs/tags/v1.0.1 refs/heads/release/1.0.1 refs/tags/v0.1.0 refs/heads/release/0.1.0
run "$work/README.md"
check "the tag and the branch of another version are not the hand-in's" counts 1 2

# 8. Nothing is in order: a FAIL line for every check, the run does not stop at the first.
web
refs
run "$work/README.md"
check "nothing in order: exit 1" exit_is 1
check "nothing in order: one FAIL line for each of the three checks, no ok line" counts 0 3

# 9. Origin cannot be asked (no network, no access): that is not "the tag is missing".
web "$url/health" 200
refs refs/tags/v1.0.0 refs/heads/release/1.0.0
ORIGIN_DOWN=1 run "$work/README.md"
check "origin that cannot be asked: exit 1" exit_is 1
check "origin that cannot be asked: the tag and the branch each get a FAIL line that says so" \
  test "$(grep -c '^FAIL .*could not ask origin' <<<"$out")" -eq 2
check "origin that cannot be asked: no line says that the tag or the branch is missing" \
  test "$(grep -c 'is not on origin' <<<"$out")" -eq 0

# 10. The usage.
run "$work/nosuch.md"
check "a README that does not exist: usage error, exit 2" exit_is 2
check "a README that does not exist: it prints the usage" grep -qF 'usage: tools/ci/handin-check.sh [<README.md>]' <<<"$out"
check "a README that does not exist: nothing is asked of the web or of origin" test -z "$calls"
run "$work/README.md" extra
check "more than one argument: usage error, exit 2" exit_is 2

# 11. The header: how it is run, and the 30-minute window of #651.
header=$(awk '/^set /{exit} {print}' "$script" 2>/dev/null)
check "the header says it is run by hand" grep -qF 'run by hand' <<<"$header"
check "the header says it is never run on a schedule or by CI" grep -qF 'never on a schedule' <<<"$header"
check "the header states the 30-minute window of #651" grep -qE '#651.*30 minutes|30 minutes.*#651' <<<"$header"

# 12. Never by CI: no workflow runs the script, so nothing on a schedule or in a pipeline asks Azure with it.
check "no workflow runs it" test "$(grep -rl 'handin-check' "$repo/.github/workflows" 2>/dev/null | wc -l)" -eq 0

# 13. The real README.md: its Running line gives the script a URL to ask. #220 and every later rewrite must keep it.
web
refs refs/tags/v1.0.0 refs/heads/release/1.0.0
run
check "the repo's README.md has a Running line with an https URL, which the script asks for /health" \
  grep -qE '^curl .* https://[^ ]+/health$' <<<"$calls"

exit $((failures > 0))
