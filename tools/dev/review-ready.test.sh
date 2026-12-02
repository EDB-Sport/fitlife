#!/usr/bin/env bash
# Tests for tools/dev/review-ready.sh (issues #462 and #789). A fake gh (passed as GH) answers from JSON
# fixtures in a temp directory and logs its calls, so no case touches GitHub.
# Usage: tools/dev/review-ready.test.sh   (from anywhere in the repo; VERBOSE=1 for the PASS lines; exit 0 = all cases pass)
. "$(dirname "${BASH_SOURCE[0]}")/../ci/test-report.sh"
set -uo pipefail

root=$(git -C "$(dirname "$0")" rev-parse --show-toplevel) || exit 2
check="$root/tools/dev/review-ready.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

fake="$work/gh"
cat > "$fake" <<'FAKE'
#!/usr/bin/env bash
# Fake gh: answers from the fixtures in $FAKE_GH_DIR, applies --jq as gh does, logs each call.
set -uo pipefail
dir=$FAKE_GH_DIR
echo "$*" >> "$dir/calls"
if [ "${FAKE_GH_FAIL:-}" = "$1 $2" ]; then echo "fake gh: failing on $1 $2" >&2; exit 1; fi
# As the real gh does with a URL holding a CR.
if [ "$1" = api ] && [[ $2 == *$'\r'* ]]; then echo 'parse "…": net/url: invalid control character in URL' >&2; exit 1; fi
jq_filter=""
prev=""
for arg in "$@"; do
  [ "$prev" = --jq ] && jq_filter=$arg
  prev=$arg
done
case "$*" in
  "pr view "*) src=pr.json ;;
  "pr list "*) src=open-prs.json ;;
  "api repos/EDB-Sport/fitlife/compare/abc123..."*) src=compare.json ;;
  "api repos/EDB-Sport/fitlife/compare/"*) p=${2##*/}; src="compare-${p%%...*}.json" ;;
  "api repos/EDB-Sport/fitlife/actions/jobs/"*)
    # The real gh prints a log with escape sequences only with the flag; an older gh doesn't know it.
    case "$*" in
      *--allow-escape-sequences*) [ -z "${FAKE_GH_OLD:-}" ] || { echo "unknown flag: --allow-escape-sequences" >&2; exit 1; } ;;
      *) [ -n "${FAKE_GH_OLD:-}" ] || { echo "the response contains terminal escape sequences" >&2; exit 1; } ;;
    esac
    p=${2%/logs}; src="log-${p##*/}.txt" ;;
  "api repos/EDB-Sport/fitlife/rules/branches/"*) src=ruleset.json ;;
  "issue list "*) src=red-issue.json ;;
  "api repos/EDB-Sport/fitlife/contents/"*) p=${2%%\?*}; src="workflow-$(basename "$p")" ;;
  *) echo "fake gh: unexpected call: $*" >&2; exit 9 ;;
esac
[ -f "$dir/$src" ] || { echo "fake gh: HTTP 404: $2" >&2; exit 1; }
# The real gh prints LF; jq on Windows prints CRLF.
if [ -n "$jq_filter" ]; then jq -r "$jq_filter" "$dir/$src" | tr -d '\r'; else cat "$dir/$src"; fi
FAKE
chmod +x "$fake"

failures=0
fx=""

# new_case: a fresh fixture directory holding an all-green PR into develop, with nothing behind develop
new_case() {
  fx=$(mktemp -d "$work/case.XXXXXX")
  cat > "$fx/pr.json" <<'JSON'
{"isDraft":false,"mergeable":"MERGEABLE","mergeStateStatus":"CLEAN","baseRefName":"develop","headRefOid":"abc123","body":"Closes #1",
 "statusCheckRollup":[
  {"__typename":"CheckRun","name":"build","status":"COMPLETED","conclusion":"SUCCESS","detailsUrl":"https://run/build"},
  {"__typename":"CheckRun","name":"test","status":"COMPLETED","conclusion":"SUCCESS","detailsUrl":"https://run/test"},
  {"__typename":"CheckRun","name":"contract","status":"COMPLETED","conclusion":"SKIPPED","detailsUrl":"https://run/contract"},
  {"__typename":"StatusContext","context":"security","state":"SUCCESS","targetUrl":"https://run/security"},
  {"__typename":"CheckRun","name":"mutation","status":"COMPLETED","conclusion":"SUCCESS","detailsUrl":"https://run/mutation"}
 ]}
JSON
  cat > "$fx/ruleset.json" <<'JSON'
[{"type":"pull_request","parameters":{}},
 {"type":"required_status_checks","parameters":{"required_status_checks":[
   {"context":"build"},{"context":"test"},{"context":"contract"},{"context":"security"}]}}]
JSON
  echo '{"ahead_by":0,"behind_by":0,"files":[]}' > "$fx/compare.json"
  echo '[]' > "$fx/open-prs.json"
  # The workflows on develop, as the contents API serves them (raw YAML): ci.yml produces required
  # checks (build, test), image-scan.yml produces none of the required ones.
  cat > "$fx/workflow-ci.yml" <<'YAML'
name: CI
on: [push]
jobs:
  build:
    runs-on: ubuntu-latest
  test:
    runs-on: ubuntu-latest
  mutation:
    runs-on: ubuntu-latest
YAML
  cat > "$fx/workflow-image-scan.yml" <<'YAML'
name: Image scan
on:
  pull_request:
jobs:
  image-scan-plan:
    runs-on: ubuntu-latest
  image-scan:
    runs-on: ubuntu-latest
YAML
}

# edit <fixture file> <jq filter>: changes one fixture in the current case
edit() {
  jq "$2" "$fx/$1" > "$fx/tmp.json" && mv "$fx/tmp.json" "$fx/$1"
}

# ci_ran <run id> <develop sha> <check>...: the checks are jobs of Actions run <run id> (job ids
# <run id>1, <run id>2, ... in the order given), and each job's log says it merged the head into <sha>.
ci_ran() {
  local run=$1 sha=$2 n=0 name
  shift 2
  for name in "$@"; do
    n=$((n + 1))
    edit pr.json "(.statusCheckRollup[] | select(.name==\"$name\")).detailsUrl = \"https://github.com/EDB-Sport/fitlife/actions/runs/$run/job/$run$n\""
    printf '2026-11-30T10:00:00Z HEAD is now at 1a2b3c4 Merge abc123 into %s\n' "$sha" > "$fx/log-$run$n.txt"
  done
}

# develop_since <sha> <file>...: the files develop changed after commit <sha>
develop_since() {
  local sha=$1
  shift
  printf '%s\n' "$@" | jq -R . | jq -s '{files: map(select(. != "") | {filename: .})}' > "$fx/compare-$sha.json"
}

# ready <want exit> <output text, or ->: runs the script on PR 1 against the current fixtures; a mismatch says what
# the script got, so a red run needs no re-run
ready() {
  local want=$1 text=$2 out code
  out=$(GH="$fake" FAKE_GH_DIR="$fx" "$check" 1 2>&1)
  code=$?
  if [ "$code" -eq "$want" ] && { [ "$text" = - ] || grep -qF -- "$text" <<<"$out"; }; then
    return 0
  fi
  echo "want exit $want with output containing '$text'; got exit $code:" >&2
  sed 's/^/      /' <<<"$out" >&2
  return 1
}

new_case
expect "all green: ready (SKIPPED and a failing non-required check don't block)" ready 0 "ready for review"
[ "$(grep -c '^pr view ' "$fx/calls")" -eq 1 ] && echo "PASS  one pr view call" || { echo "FAIL  expected one pr view call"; failures=$((failures + 1)); }

new_case; edit pr.json '(.statusCheckRollup[] | select(.name=="mutation") | .conclusion) = "FAILURE"'
expect "failing mutation (not a required check) does not block" ready 0 "ready for review"

new_case; edit pr.json '.isDraft=true'
expect "draft PR: ready (a draft can be reviewed, #470)" ready 0 "ready for review"

# The rollup isn't in time order: the run that started last decides, wherever it is listed.
new_case; edit pr.json '.statusCheckRollup |= [{"__typename":"CheckRun","name":"test","status":"COMPLETED","conclusion":"FAILURE","startedAt":"2026-11-26T10:05:00Z","detailsUrl":"https://run/test-new"}] + map(if .name=="test" then .startedAt="2026-11-26T10:00:00Z" else . end)'
expect "newer failing run listed first: not ready" ready 1 "not ready: required check test is FAILURE on the head: https://run/test-new"

new_case; edit pr.json '.statusCheckRollup |= map(if .name=="test" then .startedAt="2026-11-26T10:00:00Z" else . end) + [{"__typename":"CheckRun","name":"test","status":"COMPLETED","conclusion":"FAILURE","startedAt":"2026-11-26T10:05:00Z","detailsUrl":"https://run/test-new"}]'
expect "newer failing run listed last: not ready" ready 1 "not ready: required check test is FAILURE on the head: https://run/test-new"

new_case; edit pr.json '.statusCheckRollup |= [{"__typename":"CheckRun","name":"test","status":"COMPLETED","conclusion":"FAILURE","startedAt":"2026-11-26T09:55:00Z","detailsUrl":"https://run/test-old"}] + map(if .name=="test" then .startedAt="2026-11-26T10:00:00Z" else . end)'
expect "older failing run listed first, newer run green: ready" ready 0 "ready for review"

new_case; edit pr.json '.statusCheckRollup |= map(if .name=="test" then .startedAt="2026-11-26T10:00:00Z" else . end) + [{"__typename":"CheckRun","name":"test","status":"COMPLETED","conclusion":"FAILURE","startedAt":"2026-11-26T09:55:00Z","detailsUrl":"https://run/test-old"}]'
expect "older failing run listed last, newer run green: ready" ready 0 "ready for review"

new_case; edit pr.json '.statusCheckRollup |= [{"__typename":"CheckRun","name":"test","status":"QUEUED","conclusion":null,"startedAt":"0001-01-01T00:00:00Z","detailsUrl":"https://run/test-rerun"}] + map(if .name=="test" then .startedAt="2026-11-26T10:00:00Z" | .conclusion="FAILURE" else . end)'
expect "re-run queued after a failure (not started yet): the re-run decides" ready 1 "not ready: required check test is QUEUED on the head: https://run/test-rerun"

new_case; edit pr.json '(.statusCheckRollup[] | select(.name=="test") | .conclusion) = "FAILURE"'
expect "failing required check: named with its run link" ready 1 "not ready: required check test is FAILURE on the head: https://run/test"

new_case; edit pr.json '.statusCheckRollup |= map(select(.name != "security" and .context != "security"))'
expect "required check with no run on the head: not ready" ready 1 "not ready: required check security has no run on the head"

new_case; edit pr.json '(.statusCheckRollup[] | select(.name=="build") | .status) = "IN_PROGRESS" | (.statusCheckRollup[] | select(.name=="build") | .conclusion) = null'
expect "required check still running: not ready" ready 1 "not ready: required check build is IN_PROGRESS on the head"

new_case; edit pr.json '(.statusCheckRollup[] | select(.context=="security") | .state) = "FAILURE"'
expect "failing status context counts as a required check" ready 1 "not ready: required check security is FAILURE on the head: https://run/security"

new_case; edit pr.json '.mergeable="CONFLICTING"'
expect "conflict with the base: not ready" ready 1 "not ready: conflicts with develop"

new_case; edit pr.json '.baseRefName="feature/parent"'
expect "stacked on a branch with no open PR: broken stack" ready 1 "not ready: base feature/parent has no open PR"

new_case; edit pr.json '.baseRefName="feature/parent"'; echo '[{"headRefName":"feature/parent"}]' > "$fx/open-prs.json"
expect "stacked on an open PR's branch: ready" ready 0 "ready for review"

new_case; edit compare.json '.ahead_by=3 | .files=[{"filename":"src/x.cs"}]'
expect "behind develop, no workflow change: ready, with an info line" ready 0 "info: 3 commit(s) behind develop"

new_case; edit compare.json '.ahead_by=3 | .files=[{"filename":".github/workflows/ci.yml"},{"filename":"src/x.cs"}]'
ci_ran 11 0001d build test; develop_since 0001d .github/workflows/ci.yml src/x.cs
expect "workflow changed after the develop CI ran on: stale, merge develop in" ready 1 "not ready: CI on the head is stale: develop changed .github/workflows/ci.yml since the develop that CI ran on; update the branch from develop"

new_case; edit compare.json '.ahead_by=3 | .files=[{"filename":".github/workflows/ci.yml"},{"filename":"src/x.cs"}]'
ci_ran 11 0002d build test; develop_since 0002d src/x.cs
expect "workflow changed after the merge base, but CI ran on a develop that has the change: ready" ready 0 "ready for review"

new_case; edit compare.json '.ahead_by=3 | .files=[{"filename":"src/x.cs"}]'; ci_ran 11 0001d build test
expect "workflow change from before the merge base: ready" ready 0 "ready for review"
if grep -q 'actions/jobs/' "$fx/calls"; then
  echo "FAIL  no workflow change since the merge base: no job log should be read"
  failures=$((failures + 1))
else
  echo "PASS  no workflow change since the merge base: no job log is read"
fi

# A docs-only PR skips the .NET jobs (#568): they have no checkout, so another job of the run says it.
new_case; edit compare.json '.ahead_by=3 | .files=[{"filename":".github/workflows/ci.yml"}]'
ci_ran 11 0002d build test mutation; develop_since 0002d; rm "$fx/log-111.txt" "$fx/log-112.txt"
edit pr.json '(.statusCheckRollup[] | select(.name=="build" or .name=="test") | .conclusion) = "SKIPPED"'
expect "skipped required jobs: another job of the same run says which develop it merged" ready 0 "ready for review"

new_case; edit compare.json '.ahead_by=3 | .files=[{"filename":".github/workflows/ci.yml"}]'
ci_ran 11 0001d build test; develop_since 0001d .github/workflows/ci.yml
edit pr.json '.statusCheckRollup |= map(if .name=="build" or .name=="test" then .startedAt="2026-11-30T09:00:00Z" else . end) + map(select(.name=="build" or .name=="test") | .startedAt="2026-11-30T10:00:00Z" | .detailsUrl |= sub("runs/11/job/11"; "runs/12/job/12"))'
printf 'HEAD is now at 1a2b3c4 Merge abc123 into 0002d\n' > "$fx/log-121.txt"; cp "$fx/log-121.txt" "$fx/log-122.txt"; develop_since 0002d
expect "the newest run of a check decides which develop counts" ready 0 "ready for review"

new_case; printf 'jobs:\n  contract:\n    runs-on: ubuntu-latest\n' > "$fx/workflow-contract.yml"
edit compare.json '.ahead_by=3 | .files=[{"filename":".github/workflows/ci.yml"},{"filename":".github/workflows/contract.yml"}]'
edit pr.json '(.statusCheckRollup[] | select(.name=="contract") | .conclusion) = "SUCCESS"'
ci_ran 11 0002d build test; ci_ran 12 0001d contract
develop_since 0002d; develop_since 0001d .github/workflows/ci.yml .github/workflows/contract.yml
expect "each workflow is judged by its own run" ready 1 "not ready: CI on the head is stale: develop changed .github/workflows/contract.yml since"

new_case; edit compare.json '.ahead_by=3 | .files=[{"filename":".github/workflows/ci.yml"}]'; ci_ran 11 0002d build test; develop_since 0002d
printf 'HEAD is now at 1a2b3c4 Merge fff999 into 0002d\n' > "$fx/log-111.txt"; cp "$fx/log-111.txt" "$fx/log-112.txt"
expect "no log line for this head: cannot tell, so stale" ready 1 "not ready: CI on the head is stale: develop changed .github/workflows/ci.yml since the merge base, and no job log says which develop CI ran on; update the branch from develop"

new_case; edit compare.json '.ahead_by=3 | .files=[{"filename":".github/workflows/ci.yml"}]'; ci_ran 11 0002d build test; rm "$fx"/log-*.txt
expect "no job log can be read: exit 2, not ready" ready 2 "could not read a job log of run 11"

new_case; edit compare.json '.ahead_by=3 | .files=[{"filename":".github/workflows/ci.yml"}]'; ci_ran 11 0002d build test
expect "the merged develop cannot be compared: exit 2, not ready" ready 2 "could not compare 0002d with develop"

new_case; edit compare.json '.ahead_by=3 | .files=[{"filename":".github/workflows/ci.yml"}]'; ci_ran 11 0002d build test; develop_since 0002d
out=$(FAKE_GH_OLD=1 GH="$fake" FAKE_GH_DIR="$fx" "$check" 1 2>&1); code=$?
if [ "$code" -eq 0 ]; then
  echo "PASS  a gh without --allow-escape-sequences reads the log too"
else
  echo "FAIL  older gh: expected exit 0, got $code"
  sed 's/^/      /' <<<"$out"
  failures=$((failures + 1))
fi

new_case; edit compare.json '.ahead_by=3 | .files=[{"filename":".github/workflows/ci.yml"}]'; ci_ran 11 0002d build test; rm "$fx"/log-*.txt
edit pr.json '(.statusCheckRollup[] | select(.name=="build" or .name=="test")) |= (.status="IN_PROGRESS" | .conclusion=null)'
out=$(GH="$fake" FAKE_GH_DIR="$fx" "$check" 1 2>&1); code=$?
if [ "$code" -eq 1 ] && [ "$(grep -c '^not ready: ' <<<"$out")" -eq 2 ] && ! grep -q 'stale' <<<"$out"; then
  echo "PASS  checks still running, no finished job: only the running checks are reasons"
else
  echo "FAIL  running checks: expected exit 1 with two 'IN_PROGRESS' reasons and no stale reason, got $code"
  sed 's/^/      /' <<<"$out"
  failures=$((failures + 1))
fi

new_case; edit compare.json '.ahead_by=3 | .files=[{"filename":".github/workflows/image-scan.yml"}]'
expect "workflow with no required check changed on develop: not a reason" ready 0 "ready for review"

new_case; printf 'jobs:\n  scan:\n    name: test\n    runs-on: ubuntu-latest\n' > "$fx/workflow-image-scan.yml"; edit compare.json '.ahead_by=3 | .files=[{"filename":".github/workflows/image-scan.yml"}]'
ci_ran 12 0001d test; develop_since 0001d .github/workflows/image-scan.yml
expect "job named after a required check (name: test) counts: stale, not ready" ready 1 "not ready: CI on the head is stale: develop changed .github/workflows/image-scan.yml"

new_case; edit compare.json '.ahead_by=3 | .files=[{"filename":".github/workflows/image-scan.yml"},{"filename":".github/workflows/ci.yml"}]'
ci_ran 11 0001d build test; develop_since 0001d .github/workflows/image-scan.yml .github/workflows/ci.yml
expect "only the workflow that produces a required check is named" ready 1 "not ready: CI on the head is stale: develop changed .github/workflows/ci.yml since"

new_case; edit compare.json '.ahead_by=3 | .files=[{"filename":".github/workflows/ci.yml"}]'; rm "$fx/workflow-ci.yml"
out=$(GH="$fake" FAKE_GH_DIR="$fx" "$check" 1 2>&1); code=$?
if [ "$code" -eq 2 ] && grep -qF 'could not read .github/workflows/ci.yml on develop' <<<"$out"; then
  echo "PASS  changed workflow cannot be read on develop: exit 2, not ready"
else
  echo "FAIL  changed workflow cannot be read: expected exit 2 naming the file, got $code"
  sed 's/^/      /' <<<"$out"
  failures=$((failures + 1))
fi

new_case; edit pr.json '.mergeable="CONFLICTING" | (.statusCheckRollup[] | select(.name=="test") | .conclusion) = "FAILURE"'
out=$(GH="$fake" FAKE_GH_DIR="$fx" "$check" 1 2>&1)
if [ "$(grep -c '^not ready: ' <<<"$out")" -eq 2 ]; then
  echo "PASS  one line per reason (failing check and conflict)"
else
  echo "FAIL  one line per reason: expected 2 'not ready:' lines"
  sed 's/^/      /' <<<"$out"
  failures=$((failures + 1))
fi

# jq on Windows prints CRLF (#527): a jq on PATH that does so, whatever the platform.
real_jq=$(command -v jq)
mkdir "$work/crlf"
cat > "$work/crlf/jq" <<FAKE
#!/usr/bin/env bash
set -o pipefail
"$real_jq" "\$@" | tr -d '\r' | awk '{ printf "%s\r\n", \$0 }'
FAKE
chmod +x "$work/crlf/jq"
new_case; edit compare.json '.ahead_by=3 | .files=[{"filename":".github/workflows/ci.yml"},{"filename":".github/workflows/image-scan.yml"}]'
ci_ran 11 0001d build test; develop_since 0001d .github/workflows/ci.yml .github/workflows/image-scan.yml
out=$(PATH="$work/crlf:$PATH" GH="$fake" FAKE_GH_DIR="$fx" "$check" 1 2>&1); code=$?
if [ "$code" -eq 1 ] && [ "$(grep -c '^not ready: ' <<<"$out")" -eq 1 ] &&
  grep -qF 'not ready: CI on the head is stale: develop changed .github/workflows/ci.yml since' <<<"$out"; then
  echo "PASS  jq prints CRLF (Windows): changed workflows are read and the stale one named"
else
  echo "FAIL  jq prints CRLF: expected exit 1 with only the stale-CI reason, got $code"
  sed 's/^/      /' <<<"$out"
  failures=$((failures + 1))
fi

new_case
out=$(FAKE_GH_FAIL="pr view" GH="$fake" FAKE_GH_DIR="$fx" "$check" 1 2>&1); code=$?
if [ "$code" -eq 2 ]; then
  echo "PASS  cannot read the PR: exit 2, not 'ready'"
else
  echo "FAIL  cannot read the PR: expected exit 2, got $code"
  sed 's/^/      /' <<<"$out"
  failures=$((failures + 1))
fi

# develop is red (#787): an open develop-red issue is an info line, never a reason.
new_case; echo '[{"number":42}]' > "$fx/red-issue.json"
expect "develop is red: still ready, with an info line naming the issue" ready 0 \
  "info: develop is red (#42): merging develop in now brings the break into this PR"
new_case; echo '[]' > "$fx/red-issue.json"
expect "develop is green: ready" ready 0 "ready for review"
if GH="$fake" FAKE_GH_DIR="$fx" "$check" 1 2>&1 | grep -qF "develop is red"; then
  echo "FAIL  develop is green: no line about it"; failures=$((failures + 1))
else
  echo "PASS  develop is green: no line about it"
fi

exit $((failures > 0))
