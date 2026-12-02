#!/usr/bin/env bash
# Dismisses the earlier "changes requested" reviews of a PR when another member approves it (#1155): the dismiss
# step METHODOLOGY section 3 gives the re-reviewer (#786), so a re-review by any member unblocks the PR.
# Run by .github/workflows/dismiss-changes-requested.yml when a review is submitted. It dismisses nothing unless
# that review is an approval by someone other than the PR author who has write access (the repo is public, so
# anyone can leave an approving review). Then it dismisses each other reviewer's review that still requests changes
# and came before the approval, on a different commit (the author pushed after it, METHODOLOGY section 3: a review
# on the same commit stays, #1178). A reviewer's review that counts is their latest APPROVED, CHANGES_REQUESTED or
# DISMISSED one; a later COMMENTED review doesn't replace it, as on GitHub. Review ids grow with time, so "before"
# is a smaller id.
# Usage: tools/ci/dismiss-changes-requested.sh
#   REPO, PR_NUMBER, PR_AUTHOR, GH_TOKEN
#   REVIEW_ID, REVIEW_STATE, REVIEWER   the submitted review, from the event (REVIEW_STATE is lowercase there)
# Needs jq. Tests: tools/ci/dismiss-changes-requested.test.sh
set -uo pipefail

for name in REPO PR_NUMBER PR_AUTHOR REVIEW_ID REVIEW_STATE REVIEWER; do
  if [ -z "${!name-}" ]; then
    echo "dismiss-changes-requested: $name is required" >&2
    exit 2
  fi
done

if [ "$REVIEW_STATE" != approved ]; then
  echo "dismiss-changes-requested: the review is $REVIEW_STATE, not an approval; nothing to dismiss"
  exit 0
fi
if [ "$REVIEWER" = "$PR_AUTHOR" ]; then
  echo "dismiss-changes-requested: @$REVIEWER is the PR author; nothing to dismiss"
  exit 0
fi

permission=$(gh api "repos/$REPO/collaborators/$REVIEWER/permission") || exit 1
permission=$(jq -r '.permission' <<<"$permission")
case $permission in
  admin | maintain | write) ;;
  *)
    echo "dismiss-changes-requested: @$REVIEWER has $permission access, not write; nothing to dismiss"
    exit 0
    ;;
esac

reviews=$(gh api --paginate "repos/$REPO/pulls/$PR_NUMBER/reviews?per_page=100") || exit 1
blocking=$(jq -rs --arg approver "$REVIEWER" --argjson approval "$REVIEW_ID" '
  (add // []) as $all
  | ($all | map(select(.id == $approval)) | first | .commit_id) as $approved_commit
  | $all
  | map(select(.state == "APPROVED" or .state == "CHANGES_REQUESTED" or .state == "DISMISSED"))
  | group_by(.user.login) | map(max_by(.id))
  | map(select(.state == "CHANGES_REQUESTED" and .user.login != $approver and .id < $approval
    and $approved_commit != null and .commit_id != $approved_commit))
  | sort_by(.id) | .[] | "\(.id) \(.user.login)"' <<<"$reviews") || exit 1

if [ -z "$blocking" ]; then
  echo "dismiss-changes-requested: no review on an earlier commit requests changes"
  exit 0
fi

status=0
while read -r id login; do
  echo "dismiss-changes-requested: dismissing review $id by @$login"
  gh api -X PUT "repos/$REPO/pulls/$PR_NUMBER/reviews/$id/dismissals" \
    -f message="re-reviewed by @$REVIEWER, reasons resolved" -f event=DISMISS >/dev/null || status=1
done <<<"$blocking"
exit "$status"
