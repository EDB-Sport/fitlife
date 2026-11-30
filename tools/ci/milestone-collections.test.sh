#!/usr/bin/env bash
# Tests for tools/ci/milestone-collections.sh (issue #694). Each case runs the script in a fixture repo with a stub
# `npx` that logs its arguments, so no Node and no Azure is needed.
# Usage: tools/ci/milestone-collections.test.sh   (exit code 0 = every case passes)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

here=$(cd "$(dirname "$0")" && pwd)
script="$here/milestone-collections.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
failures=0

# Stub: each call is one line in $work/calls, the globals file it was given is copied to $work/globals.json and its
# path noted in $work/globals-path. It fails for a collection named *failing*.
mkdir -p "$work/bin" "$work/tmp"
cat > "$work/bin/npx" <<'EOF'
#!/usr/bin/env bash
echo "npx $*" >> "$WORK/calls"
previous=""
for argument in "$@"; do
  if [ "$previous" = --globals ]; then
    cp "$argument" "$WORK/globals.json"
    echo "$argument" > "$WORK/globals-path"
  fi
  previous=$argument
done
[[ "$*" == *failing* ]] && exit 1
exit 0
EOF
chmod +x "$work/bin/npx"

# fixture <name...>: a git repo with one commit and these collections in tests/postman/e2e. Prints its path.
fixture() {
  local repo name
  repo=$(mktemp -d "$work/repo.XXXXXX")
  mkdir -p "$repo/tests/postman/e2e" "$repo/tests/postman/environments"
  touch "$repo/tests/postman/e2e/.gitkeep" "$repo/tests/postman/environments/azure.postman_environment.json"
  for name in "$@"; do echo '{}' > "$repo/tests/postman/e2e/$name.postman_collection.json"; done
  git -C "$repo" init -q
  git -C "$repo" -c user.name=t -c user.email=t@example.test commit -q --allow-empty -m fixture
  echo "$repo"
}

# run <repo> <collections>: sets $status, $out, $calls and $page (the step summary page)
run() {
  : > "$work/calls"
  : > "$work/summary.md"
  rm -f "$work/globals.json" "$work/globals-path"
  out=$(cd "$1" && PATH="$work/bin:$PATH" WORK="$work" TMPDIR="$work/tmp" RUNNER_TEMP="$work/tmp" \
    GITHUB_STEP_SUMMARY="$work/summary.md" COLLECTIONS="$2" PUBLIC_URL=https://fitlife.example.test \
    DEMO_MEDLEM_PASSWORD=made-up-medlem DEMO_TRAENER_PASSWORD=made-up-traener DEMO_ADMIN_PASSWORD=made-up-admin \
    "$script" 2>&1)
  status=$?
  calls=$(cat "$work/calls")
  page=$(cat "$work/summary.md")
}

# check <description> <condition...>
check() {
  local description=$1
  shift
  if "$@"; then
    echo "PASS  $description"
  else
    echo "FAIL  $description"
    test_report_got "$@"
    test_report_tail output "$out"
    test_report_tail calls "$calls"
    test_report_tail summary "$page"
    failures=$((failures + 1))
  fi
}
has() { grep -qF -- "$2" <<<"$1"; }
lacks() { ! has "$@"; }
ran() { grep -o 'e2e/[a-z0-9-]*\.postman' <<<"$calls" | sed 's|e2e/||; s|\.postman||' | tr '\n' ' '; }

# 1. all: every collection, in order, against the deployed URL with environments/azure.
repo=$(fixture booking-flow waitlist-flow)
run "$repo" all
check "all: it passes when every collection does" test "$status" -eq 0
check "all: every collection in e2e runs, in order" test "$(ran)" = "booking-flow waitlist-flow "
check "it runs Newman with the smoke test's version" has "$calls" "npx --yes newman@6.2.3 run tests/postman/e2e/booking-flow.postman_collection.json"
check "with the azure environment" has "$calls" "--environment tests/postman/environments/azure.postman_environment.json"
check "against the deployed URL" has "$calls" "--env-var baseUrl=https://fitlife.example.test"
check "with a JUnit report per collection" has "$calls" "--reporters cli,junit --reporter-junit-export newman/e2e-waitlist-flow.xml"
check "the summary page lists each collection that ran and passed" has "$page" "| booking-flow | passed |"
check "the summary page lists the second one too" has "$page" "| waitlist-flow | passed |"
check "the summary page names the deployed commit" has "$page" "$(git -C "$repo" rev-parse HEAD)"
check "no password is on a command line" lacks "$calls" "made-up-"
check "the globals file carries the three demo passwords" test "$(jq -r '[.values[] | "\(.key)=\(.value)"] | join(" ")' "$work/globals.json" 2>/dev/null)" \
  = "medlemPassword=made-up-medlem traenerPassword=made-up-traener adminPassword=made-up-admin"
check "the globals file is gone afterwards" test -s "$work/globals-path" -a ! -e "$(cat "$work/globals-path" 2>/dev/null || echo /)"

# 2. A failing collection: the others still run, the run fails, and the page says which.
run "$(fixture a-failing booking-flow)" all
check "a failing collection fails the run" test "$status" -eq 1
check "the collections after it still run" test "$(ran)" = "a-failing booking-flow "
check "the summary page says it failed" has "$page" "| a-failing | failed |"
check "and that the other passed" has "$page" "| booking-flow | passed |"
check "an error annotation names it" has "$out" "::error::"

# 3. Named collections, separated by spaces or commas: only those.
run "$(fixture booking-flow freeze-flow waitlist-flow)" "waitlist-flow, booking-flow"
check "named collections pass" test "$status" -eq 0
check "only the named collections run, in the order given" test "$(ran)" = "waitlist-flow booking-flow "

# 4. A name with no collection: the run fails and says so.
run "$(fixture booking-flow)" "booking-flow waitlist-flow"
check "a missing collection fails the run" test "$status" -eq 1
check "the existing one still runs" test "$(ran)" = "booking-flow "
check "the summary page says which was not found" has "$page" "| waitlist-flow | not found |"

# 5. A name that leaves the folder is refused.
run "$(fixture booking-flow)" "../smoke/thin-slice"
check "a path is not a collection name" test "$status" -eq 1
check "nothing runs for it" test -z "$calls"

# 6. No collection at all: a green run would prove nothing.
run "$(fixture)" all
check "an empty e2e folder fails the run" test "$status" -eq 1
check "Newman is not started" test -z "$calls"
check "the summary page says nothing was checked" has "$page" "nothing was checked"

[ "$failures" -eq 0 ]
