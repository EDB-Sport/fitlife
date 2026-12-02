#!/usr/bin/env bash
# Tests for tools/ci/dismiss-changes-requested.sh (#1155), with a fake gh: which earlier "changes requested"
# reviews an approval dismisses, the dismissal message, and the reviews that are left alone.
# Needs jq. Usage: tools/ci/dismiss-changes-requested.test.sh   (exit 0 = every case passes)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

here=$(cd "$(dirname "$0")" && pwd)
script="$here/dismiss-changes-requested.sh"
failures=0
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

# A fake gh: logs each call to $FAKE_GH_DIR/gh.log; the permission call prints $FAKE_PERMISSION, the reviews call
# prints $FAKE_REVIEWS (what `gh api --paginate` prints: one JSON array per page).
mkdir -p "$work/bin"
cat >"$work/bin/gh" <<'GH'
#!/usr/bin/env bash
echo "gh $*" >>"$FAKE_GH_DIR/gh.log"
case "$*" in
  *"/permission"*) printf '{"permission":"%s"}\n' "$FAKE_PERMISSION" ;;
  *"/dismissals"*) ;;
  *"/reviews"*) printf '%s\n' "$FAKE_REVIEWS" ;;
esac
exit 0
GH
chmod +x "$work/bin/gh"

# review <id> <login> <STATE> [commit]: one review as the reviews API returns it. The commit defaults to "head"
# for an approval and "older" for any other review, so the author has pushed after it unless a case says otherwise.
review() {
  local commit="older"
  [ "$3" = APPROVED ] && commit="head"
  printf '{"id":%s,"user":{"login":"%s"},"state":"%s","commit_id":"%s"}' "$1" "$2" "$3" "${4-$commit}"
}

# run <review id> <review state> <reviewer> <reviews json>: runs the script on PR 7 by "author";
# its output in $out, its exit code in $status, and the reviews it dismissed in $dismissed ("<id> <message>" lines)
run() {
  rm -f "$work/gh.log"
  out=$(PATH="$work/bin:$PATH" FAKE_GH_DIR="$work" FAKE_PERMISSION="${PERMISSION-write}" FAKE_REVIEWS="$4" \
    GH_TOKEN=x REPO=EDB-Sport/fitlife PR_NUMBER=7 PR_AUTHOR=author \
    REVIEW_ID="$1" REVIEW_STATE="$2" REVIEWER="$3" "$script" 2>&1)
  status=$?
  dismissed=$(sed -n 's|.*/reviews/\([0-9]*\)/dismissals.*message=\(.*\) -f event=DISMISS$|\1 \2|p' "$work/gh.log" 2>/dev/null)
}

# check <case name> <expected dismissed lines>
check() {
  if [ "$status" -eq 0 ] && [ "$dismissed" = "$2" ]; then
    pass "$1"
  else
    fail "$1 (exit $status)"
    echo "      want dismissed: '$2'"
    echo "      got dismissed:  '$dismissed'"
    test_report_tail out "$out"
  fi
}

run 20 approved bob "[$(review 10 alice CHANGES_REQUESTED),$(review 20 bob APPROVED)]"
check "an approval dismisses another reviewer's earlier changes requested" \
  "10 re-reviewed by @bob, reasons resolved"

run 30 approved bob "[$(review 10 alice CHANGES_REQUESTED),$(review 20 carol CHANGES_REQUESTED),$(review 30 bob APPROVED)]"
check "an approval dismisses every earlier changes requested" \
  "10 re-reviewed by @bob, reasons resolved
20 re-reviewed by @bob, reasons resolved"

run 20 approved bob "[$(review 20 bob APPROVED),$(review 30 alice CHANGES_REQUESTED)]"
check "a changes requested after the approval stays" ""

run 20 approved bob "[$(review 10 alice CHANGES_REQUESTED head),$(review 20 bob APPROVED)]"
check "a changes requested on the commit the approval is on stays (nothing was pushed since, #1178)" ""

run 20 approved bob "[$(review 10 alice CHANGES_REQUESTED),$(review 15 alice COMMENTED),$(review 20 bob APPROVED)]"
check "a comment after changes requested doesn't replace it, so it is dismissed" \
  "10 re-reviewed by @bob, reasons resolved"

run 30 approved bob "[$(review 10 alice CHANGES_REQUESTED),$(review 20 alice APPROVED),$(review 30 bob APPROVED)]"
check "a changes requested its own reviewer replaced with an approval stays" ""

run 30 approved bob "[$(review 10 alice DISMISSED),$(review 30 bob APPROVED)]"
check "an already dismissed review stays" ""

run 20 approved bob "[$(review 10 bob CHANGES_REQUESTED),$(review 20 bob APPROVED)]"
check "the approver's own earlier changes requested stays (their approval replaces it)" ""

run 20 approved bob "[$(review 10 alice CHANGES_REQUESTED)]
[$(review 20 bob APPROVED)]"
check "reviews over two pages" "10 re-reviewed by @bob, reasons resolved"

for state in commented changes_requested; do
  run 20 "$state" bob "[$(review 10 alice CHANGES_REQUESTED),$(review 20 bob "$(tr '[:lower:]' '[:upper:]' <<<"$state")")]"
  check "a $state review dismisses nothing" ""
done

run 20 approved author "[$(review 10 alice CHANGES_REQUESTED),$(review 20 author APPROVED)]"
check "an approval by the PR author dismisses nothing" ""

PERMISSION="read" run 20 approved stranger "[$(review 10 alice CHANGES_REQUESTED),$(review 20 stranger APPROVED)]"
check "an approval by someone without write access dismisses nothing (the repo is public)" ""

out=$(PATH="$work/bin:$PATH" FAKE_GH_DIR="$work" REVIEW_STATE=approved "$script" 2>&1)
status=$?
if [ "$status" -eq 2 ]; then
  pass "missing inputs exit 2"
else
  fail "missing inputs exit 2 (exit $status)"
  test_report_tail out "$out"
fi

exit $((failures > 0))
