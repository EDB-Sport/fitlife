#!/usr/bin/env bash
# Tests for tools/ci/develop-red.sh (#787): a red push to develop opens one issue "develop is red", and the next
# green one closes it. A fake gh (passed as GH) answers from JSON fixtures and logs its calls, so no case
# touches GitHub.
# Usage: tools/ci/develop-red.test.sh   (from anywhere in the repo; VERBOSE=1 for the PASS lines; exit 0 = all pass)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

root=$(git -C "$(dirname "$0")" rev-parse --show-toplevel) || exit 2
script="$root/tools/ci/develop-red.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
failures=0

cat >"$work/gh" <<'FAKE'
#!/usr/bin/env bash
# Fake gh: answers from the fixtures in $FAKE_GH_DIR, applies --jq as gh does, logs each call.
set -uo pipefail
dir=$FAKE_GH_DIR
echo "$*" >>"$dir/calls"
if [ -n "${FAKE_GH_FAIL:-}" ] && [[ "$*" == *"$FAKE_GH_FAIL"* ]]; then echo "fake gh: failing" >&2; exit 1; fi
jq_filter="" prev=""
for arg in "$@"; do
  [ "$prev" = --jq ] && jq_filter=$arg
  prev=$arg
done
case "$*" in
  "api repos/o/r/rules/branches/develop"*) src=ruleset.json ;;
  "api repos/o/r/commits/"*"/check-runs"*) src=check-runs.json ;;
  "api repos/o/r/check-runs/"*"/annotations"*) src=annotations.json ;;
  "api repos/o/r/actions/runs"*) src=runs.json ;;
  "api repos/o/r/compare/"*) src=compare.json ;;
  "issue list "*) src=issues.json ;;
  "issue create "*) echo "https://github.com/o/r/issues/9"; exit 0 ;;
  "issue close "* | "label create "*) exit 0 ;;
  *) echo "fake gh: unexpected call: $*" >&2; exit 9 ;;
esac
if [ -n "$jq_filter" ]; then jq -r "$jq_filter" "$dir/$src"; else cat "$dir/$src"; fi
FAKE
chmod +x "$work/gh"

# new_case: a commit whose four push workflows and required checks are all green, with no open issue
new_case() {
  fx=$(mktemp -d "$work/case.XXXXXX")
  : >"$fx/calls"
  cat >"$fx/ruleset.json" <<'JSON'
[{"type":"required_status_checks","parameters":{"required_status_checks":[{"context":"build"},{"context":"api-tests"}]}}]
JSON
  checks success success success
  runs completed success
  echo '[{"annotation_level":"warning","message":"a warning"},{"annotation_level":"failure","message":"error CS1002: ; expected"}]' \
    >"$fx/annotations.json"
  echo '[]' >"$fx/issues.json"
  echo '{"status":"ahead"}' >"$fx/compare.json"
}

# checks <build> <api-tests> <mutation, not required>: the commit's check runs
checks() {
  cat >"$fx/check-runs.json" <<JSON
{"check_runs":[
 {"id":1,"name":"build","status":"completed","conclusion":"$1","html_url":"https://run/build"},
 {"id":2,"name":"api-tests","status":"completed","conclusion":"$2","html_url":"https://run/api-tests"},
 {"id":3,"name":"mutation","status":"completed","conclusion":"$3","html_url":"https://run/mutation"}]}
JSON
}

# runs <status> <conclusion of api-tests>: the commit's push runs, the three others green
runs() {
  cat >"$fx/runs.json" <<JSON
{"workflow_runs":[
 {"name":"CI","status":"completed","conclusion":"success"},
 {"name":"deploy-check","status":"completed","conclusion":"success"},
 {"name":"security","status":"completed","conclusion":"success"},
 {"name":"develop-images","status":"in_progress","conclusion":null},
 {"name":"api-tests","status":"$1","conclusion":"$2"}]}
JSON
}

open_issue() { echo '[{"number":7,"body":"Red commit: aaa111\n"}]' >"$fx/issues.json"; }

run() {
  out=$(FAKE_GH_DIR="$fx" GH="$work/gh" REPO=o/r SHA=bbb222 "$script" 2>&1)
  status=$?
  calls=$(cat "$fx/calls")
}

check() { # check <description> <command...>
  if "${@:2}"; then
    echo "PASS  $1"
  else
    echo "FAIL  $1"
    echo "      exit: $status"
    test_report_tail out "$out"
    test_report_tail call "$calls"
    failures=$((failures + 1))
  fi
}
called() { grep -qF -- "$1" <<<"$calls"; }
not_called() { ! called "$1"; }

new_case; checks failure success success; run
check "a failed required check: exit 0" test "$status" = 0
check "a failed required check: opens the issue \"develop is red\" with the label" \
  called "issue create -R o/r --title develop is red --label develop-red"
check "the issue names the failing check and its run" called "build: https://run/build"
check "the issue gives its first error, not a warning" called "error CS1002: ; expected"
check "the issue names the merge commit" called "Red commit: bbb222"

new_case; checks failure success success; open_issue; run
check "red again while the issue is open: no second issue" not_called "issue create"
check "red again while the issue is open: it stays open" not_called "issue close"

new_case; checks success success failure; run
check "only a check that isn't required fails: no issue" not_called "issue create"

new_case; open_issue; run
check "the next green push: closes the issue" called "issue close 7 -R o/r"

new_case; open_issue; echo '{"status":"identical"}' >"$fx/compare.json"; run
check "a re-run that turns the red commit green: closes the issue" called "issue close 7"

new_case; open_issue; echo '{"status":"behind"}' >"$fx/compare.json"; run
check "a green run of an older commit than the red one: the issue stays" not_called "issue close"

new_case; open_issue; runs in_progress null; run
check "a push workflow still running: the issue stays" not_called "issue close"

new_case; open_issue; runs completed cancelled; checks success cancelled success; run
check "a cancelled run: the issue stays" not_called "issue close"
check "a cancelled run: no new issue" not_called "issue create"

new_case; open_issue; echo '{"workflow_runs":[{"name":"CI","status":"completed","conclusion":"success"}]}' >"$fx/runs.json"; run
check "a push workflow that hasn't started: the issue stays" not_called "issue close"

new_case; run
check "green with no open issue: exit 0" test "$status" = 0
check "green with no open issue: nothing opened or closed" not_called "issue c"

new_case; checks failure success success; FAKE_GH_FAIL="check-runs" run
check "gh fails: exit 2" test "$status" = 2
check "gh fails: nothing opened" not_called "issue create"

exit $((failures > 0))
