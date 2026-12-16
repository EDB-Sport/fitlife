#!/usr/bin/env bash
# Tests for tools/ci/tdd-pages.sh (#1378): the TDD page of the GitHub Pages site, on a fixture git repo with made-up
# red: and green: commits, so nothing reaches GitHub.
# Usage: tools/ci/tdd-pages.test.sh   (exit code 0 = every case passes)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

here=$(cd "$(dirname "$0")" && pwd)
script="$here/tdd-pages.sh"
failures=0
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT

# The fixture repo. commit <day> <subject> [<file>...]: a commit on 2026-11-<day> 10:00 UTC that changes the files;
# its sha goes to $sha.
fixture=$tmp/repo
git init -q -b develop "$fixture"
git -C "$fixture" config user.name fixture && git -C "$fixture" config user.email fixture@example.org
commit() {
  local day=$1 subject=$2 file
  shift 2
  for file in "$@"; do mkdir -p "$fixture/$(dirname "$file")" && echo "$subject" >> "$fixture/$file"; done
  git -C "$fixture" add -A
  GIT_AUTHOR_DATE="2026-11-${day}T10:00:00Z" GIT_COMMITTER_DATE="2026-11-${day}T10:00:00Z" \
    git -C "$fixture" commit -q --allow-empty -m "$subject"
  sha=$(git -C "$fixture" rev-parse HEAD)
}
commit 01 "setup: the solution" README.md
# #10: red: then green:, then a second green: that changes another service
commit 02 "red: a member books a class session (#10)" tests/BookingService.Tests/BookTests.cs
red10=$sha
commit 03 "green: a member books a class session (#10)" src/BookingService/Book.cs src/MembershipService/Member.cs
green10=$sha
commit 05 "green: the booking also cancels (#10)" src/TrainingService/Plan.cs
green10b=$sha
# #11: a green: with no red:
commit 04 "green: a member signs up (#11)" src/BookingService/SignUp.cs
green11=$sha
# #12: only a red:
commit 06 "red: a trainer plans a session (#12)" tests/TrainingService.Tests/PlanTests.cs
red12=$sha
# #13: the green: before the red:
commit 07 "green: a reminder is sent (#13)" src/NotificationService/Reminder.cs
green13=$sha
commit 08 "red: a reminder is sent (#13)" tests/NotificationService.Tests/ReminderTests.cs
red13=$sha
# #14: red: and green: only in the body, not the subject
git -C "$fixture" commit -q --allow-empty -m "fix: a typo (#14)" -m "red: not a red commit" -m "green: not a green commit"

# run_script [<checkout>]: runs the script on the fixture repo (or <checkout>) into $tmp/site; exit code in $status
run_script() {
  rm -rf "$tmp/site"
  (cd "$tmp" && REPO=o/r SITE="$tmp/site" CHECKOUT="${1:-$fixture}" NOW=2026-12-10T12:00:00Z "$script") >"$tmp/out" 2>&1
  status=$?
}
page=$tmp/site/tdd/index.html
row() { grep "href=\"https://github.com/o/r/issues/$1\"" "$page" 2>/dev/null; } # row <issue>: its table row
service() { grep -E "<th scope=\"row\">$1</th>" "$page" 2>/dev/null; }           # service <name>: its count row

run_script
[ "$status" -eq 0 ] && [ -f "$page" ] && pass "the page is written to site/tdd/index.html" ||
  { fail "the page is written to site/tdd/index.html (exit $status)"; test_report_tail out "$(cat "$tmp/out")"; }

# red: then green:
row 10 | grep -q "href=\"https://github.com/o/r/commit/$red10\">${red10:0:7}</a> 2026-11-02" &&
  pass "red: then green:: the row links the first red: commit to GitHub, with its date" ||
  { fail "red: then green:: the row links the first red: commit to GitHub, with its date"; test_report_tail row "$(row 10)"; }
row 10 | grep -q "href=\"https://github.com/o/r/commit/$green10\">${green10:0:7}</a> 2026-11-03" &&
  ! row 10 | grep -q "$green10b" &&
  pass "red: then green:: the row links the first green: commit, not a later one, with its date" ||
  { fail "red: then green:: the row links the first green: commit, not a later one, with its date"; test_report_tail row "$(row 10)"; }
row 10 | grep -q '<td>yes</td>' && pass "red: then green:: the red: came first" ||
  { fail "red: then green:: the red: came first"; test_report_tail row "$(row 10)"; }
row 10 | grep -q '<td>BookingService, MembershipService</td>' &&
  pass "red: then green:: the services the first green: commit changes, from src/<Service>/" ||
  { fail "red: then green:: the services the first green: commit changes, from src/<Service>/"; test_report_tail row "$(row 10)"; }
[ "$(row 10 | wc -l)" -eq 1 ] && pass "one row per issue number" || fail "one row per issue number (found $(row 10 | wc -l))"

# a green: with no red:
row 11 | grep -q "href=\"https://github.com/o/r/commit/$green11\"" && row 11 | grep -q '<td>no red: commit</td>' &&
  row 11 | grep -q '<td>no</td>' &&
  pass "a green: with no red:: the row has the green: commit, says there is no red: and that it did not come first" ||
  { fail "a green: with no red:: the row has the green: commit, says there is no red: and that it did not come first"; test_report_tail row "$(row 11)"; }

# only a red:
row 12 | grep -q "href=\"https://github.com/o/r/commit/$red12\"" && row 12 | grep -q '<td>no green: commit</td>' &&
  pass "only a red:: the row has the red: commit and says there is no green: yet" ||
  { fail "only a red:: the row has the red: commit and says there is no green: yet"; test_report_tail row "$(row 12)"; }

# the green: before the red:
row 13 | grep -q "$red13" && row 13 | grep -q "$green13" && row 13 | grep -q '<td>no</td>' &&
  pass "a green: before the red:: the red: did not come first" ||
  { fail "a green: before the red:: the red: did not come first"; test_report_tail row "$(row 13)"; }

! row 14 | grep -q . && pass "red: and green: in a commit's body, not its subject, are not counted" ||
  fail "red: and green: in a commit's body, not its subject, are not counted"

# The count per service, above the table: issues whose first green: commit changes the service, and of those how many
# with the red: first
service BookingService | grep -q '<td>2</td><td>1</td>' && service MembershipService | grep -q '<td>1</td><td>1</td>' &&
  service NotificationService | grep -q '<td>1</td><td>0</td>' && ! service TrainingService | grep -q . &&
  pass "a count per service: the issues whose first green: changes it, and of those with the red: first" ||
  { fail "a count per service: the issues whose first green: changes it, and of those with the red: first"; test_report_tail page "$(cat "$page" 2>/dev/null)"; }
count_line=$(grep -n '<th scope="row">BookingService</th>' "$page" 2>/dev/null | head -1 | cut -d: -f1)
row_line=$(grep -n 'href="https://github.com/o/r/issues/10"' "$page" 2>/dev/null | head -1 | cut -d: -f1)
[ -n "$count_line" ] && [ -n "$row_line" ] && [ "$count_line" -lt "$row_line" ] &&
  pass "the count per service is above the table" || fail "the count per service is above the table"

# Page structure (#1360, #1363): one main, a viewport meta, the shared stylesheet, every table with a caption and
# every header cell with a scope
[ "$(grep -o '<main>' "$page" 2>/dev/null | wc -l)" -eq 1 ] && pass "the page has its content in one <main>" ||
  fail "the page has its content in one <main>"
grep -qF '<meta name="viewport" content="width=device-width, initial-scale=1">' "$page" 2>/dev/null &&
  pass "the page has a viewport meta" || fail "the page has a viewport meta"
style=$(awk '/^<style>$/ { inside = 1; next } /^<\/style>/ { inside = 0 } inside' "$page" 2>/dev/null)
[ "$style" = "$(cat "$here/pages.css")" ] && pass "the page's stylesheet is tools/ci/pages.css" ||
  fail "the page's stylesheet is tools/ci/pages.css"
tables=$(grep -o '<table>' "$page" 2>/dev/null | wc -l)
[ "$tables" -eq 2 ] && [ "$(grep -o '<table><caption>[^<]' "$page" | wc -l)" -eq 2 ] &&
  pass "both tables have a caption" || fail "both tables have a caption (found $tables tables)"
grep -q '<th scope="col">' "$page" 2>/dev/null && ! grep -qE '<th>|<th [^s]' "$page" &&
  pass "every header cell has a scope" || fail "every header cell has a scope"
grep -q 'href="../index.html"' "$page" 2>/dev/null && pass "the page links back to the reports" ||
  fail "the page links back to the reports"

# A shallow checkout has no history to read: the script fails and writes nothing
git clone -q --depth 1 "file://$fixture" "$tmp/shallow" 2>/dev/null
run_script "$tmp/shallow"
[ "$status" -eq 1 ] && [ ! -e "$page" ] && grep -q 'shallow' "$tmp/out" &&
  pass "a shallow checkout: exit 1, nothing written, and it says why" ||
  { fail "a shallow checkout: exit 1, nothing written, and it says why (exit $status)"; test_report_tail out "$(cat "$tmp/out")"; }

(cd "$tmp" && REPO="" CHECKOUT="$fixture" "$script") >/dev/null 2>&1
[ $? -eq 2 ] && pass "no REPO: exit 2" || fail "no REPO: exit 2"

exit $((failures > 0))
