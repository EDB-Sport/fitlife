#!/usr/bin/env bash
# Tests for tools/ci/back-merge-pr.sh (issue #341): after a release on main, the back-merge PR main → develop.
# In a throwaway repo with a fake gh: the title and body it builds, that tools/ci/check-pr-body.sh accepts the body,
# that it opens a PR when none is open and updates the open one otherwise, and that it does nothing when develop
# already has main. Then the back-merge job in .github/workflows/release.yml (needs PyYAML, like the other workflow tests).
# Needs git and perl. Usage: tools/ci/back-merge-pr.test.sh   (from anywhere in the repo; exit 0 = all pass)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
repo="$work/repo"
failures=0

pass_or_fail() { # pass_or_fail <description> <exit code of the check>
  if [ "$2" -eq 0 ]; then
    echo "PASS  $1"
  else
    echo "FAIL  $1 (script exit $status)"
    test_report_tail out "$out"
    failures=$((failures + 1))
  fi
}
has() { grep -qF -- "$2" <<<"$1"; }
empty() { [ -z "$1" ]; }

# A fake gh: logs each call to $work/gh.log, copies a --body-file to $work/body.md,
# and for "pr list" prints $FAKE_OPEN_PR (the number of an open back-merge PR, or nothing)
mkdir -p "$work/bin"
cat >"$work/bin/gh" <<'GH'
#!/usr/bin/env bash
echo "gh $*" >>"$FAKE_GH_DIR/gh.log"
prev=
for arg in "$@"; do
  [ "$prev" = --body-file ] && cp "$arg" "$FAKE_GH_DIR/body.md"
  prev=$arg
done
if [ "$1 $2" = "pr list" ]; then
  echo "${FAKE_OPEN_PR-}"
fi
exit 0
GH
chmod +x "$work/bin/gh"

# run [args]: runs the script in the repo after a release with tags $TAGS, output in $out, gh calls in $calls
run() {
  rm -f "$work/gh.log" "$work/body.md"
  out=$(cd "$repo" && PATH="$work/bin:$PATH" FAKE_GH_DIR="$work" GITHUB_REPOSITORY=EDB-Sport/fitlife \
    TAGS="${TAGS-}" tools/ci/back-merge-pr.sh "$@" 2>&1)
  status=$?
  calls=$(cat "$work/gh.log" 2>/dev/null)
}

git init -q -b develop "$repo"
git -C "$repo" config user.email test@example.invalid
git -C "$repo" config user.name test
mkdir -p "$repo/tools/ci"
cp "$here/back-merge-pr.sh" "$repo/tools/ci/"
git -C "$repo" add -A && git -C "$repo" commit -qm "develop"
git -C "$repo" update-ref refs/remotes/origin/develop HEAD
git -C "$repo" checkout -q -b main
git -C "$repo" commit -q --allow-empty -m "Merge pull request #313 from EDB-Sport/release/0.1.0"

# The title and body
TAGS="bookingservice/v1.1.0 v0.1.0"
run --print
pass_or_fail "the title names the release ref" "$(has "$out" "Back-merge release/0.1.0 into develop"; echo $?)"
pass_or_fail "the body refers to the release PR on its first line" "$(sed -n 2p <<<"$out" | grep -qx 'Refs #313'; echo $?)"
pass_or_fail "the body lists the release tags" "$(has "$out" '`bookingservice/v1.1.0`, `v0.1.0`'; echo $?)"
pass_or_fail "the body says how to resolve a merge conflict on a branch" "$(has "$out" "merge conflict"; echo $?)"
pass_or_fail "--print calls no gh" "$(empty "$calls"; echo $?)"

body=$(sed 1d <<<"$out")
check_out=$(PR_BODY="$body" HEAD_REF=main PR_AUTHOR="fitlife-release-bot[bot]" bash "$here/check-pr-body.sh" 2>&1)
check_status=$?
out=$check_out
pass_or_fail "tools/ci/check-pr-body.sh accepts the body" "$check_status"

TAGS=""
run --print
pass_or_fail "a merge that released no new version says so" "$(has "$out" "No new version was tagged"; echo $?)"

# No back-merge PR open: one is opened, with main itself as its head
TAGS="bookingservice/v1.1.0 v0.1.0"
FAKE_OPEN_PR="" run
pass_or_fail "it looks for an open PR main → develop" "$(has "$calls" "gh pr list --repo EDB-Sport/fitlife --base develop --head main --state open"; echo $?)"
pass_or_fail "with none open it opens one from main into develop" \
  "$(has "$calls" "gh pr create --repo EDB-Sport/fitlife --base develop --head main --title Back-merge release/0.1.0 into develop --body-file"; echo $?)"
pass_or_fail "the opened PR gets the body" "$(grep -qx 'Refs #313' "$work/body.md"; echo $?)"
pass_or_fail "it exits 0 after opening the PR" "$status"

# A back-merge PR is open: it is updated, and no second one is opened
FAKE_OPEN_PR=320 run
pass_or_fail "with one open it updates that PR" \
  "$(has "$calls" "gh pr edit 320 --repo EDB-Sport/fitlife --title Back-merge release/0.1.0 into develop --body-file"; echo $?)"
pass_or_fail "with one open it opens no second PR" "$(! has "$calls" "pr create"; echo $?)"

# A hotfix
git -C "$repo" commit -q --allow-empty -m "Merge pull request #330 from EDB-Sport/hotfix/bookingservice-1.1.1"
TAGS="bookingservice/v1.1.1"
run --print
pass_or_fail "a hotfix's title names the hotfix branch" "$(has "$out" "Back-merge hotfix/bookingservice-1.1.1 into develop"; echo $?)"

# develop already has main: nothing to back-merge, no PR
git -C "$repo" update-ref refs/remotes/origin/develop HEAD
FAKE_OPEN_PR="" run
pass_or_fail "develop that already has main gets no PR" "$([ "$status" -eq 0 ] && ! has "$calls" "pr create"; echo $?)"
pass_or_fail "develop that already has main is reported" "$(has "$out" "develop already has main"; echo $?)"

# The back-merge job in release.yml
file="$(git -C "$here" rev-parse --show-toplevel)/.github/workflows/release.yml"
if ! python3 -I -c 'import yaml' 2>/dev/null; then
  if [ "${CI:-}" = true ]; then
    echo "FAIL  PyYAML is not installed, so the release.yml cases can't run in CI (pip install pyyaml)"
    failures=$((failures + 1))
  else
    echo "SKIP: PyYAML not installed (pip install pyyaml): release.yml not checked"
  fi
else
  python3 -I - "$file" <<'PY' || failures=$((failures + 1))
import sys
import yaml

with open(sys.argv[1], encoding="utf-8") as f:
    workflow = yaml.safe_load(f)

failures = []

def check(ok, message):
    print(("PASS  " if ok else "FAIL  ") + message)
    if not ok:
        failures.append(message)

job = workflow.get("jobs", {}).get("back-merge", {})
check(bool(job), "release.yml has a back-merge job")
check("tags" in (job.get("needs") or []), "the back-merge job runs after the tags job")
condition = str(job.get("if", ""))
check("github.event_name == 'push'" in condition, "the back-merge job runs only on a push to main")
check("needs.tags.result" in condition, "the back-merge job also runs when the tags job was skipped, and not after a failed one")
steps = job.get("steps", [])
token = next((s for s in steps if str(s.get("uses", "")).startswith("actions/create-github-app-token@")), None)
check(token is not None, "a step gets a token from actions/create-github-app-token")
inputs = (token or {}).get("with") or {}
check(inputs.get("client-id") == "${{ vars.RELEASE_BOT_CLIENT_ID }}", "the token uses client-id from vars.RELEASE_BOT_CLIENT_ID")
check(inputs.get("private-key") == "${{ secrets.RELEASE_BOT_PRIVATE_KEY }}", "the token uses private-key from secrets.RELEASE_BOT_PRIVATE_KEY")
check("app-id" not in inputs, "the token step doesn't use the legacy app-id")
check("owner" not in inputs and "repositories" not in inputs, "owner and repositories are empty, so the token covers only this repo")
permissions = {k: v for k, v in inputs.items() if k.startswith("permission-")}
check(permissions == {"permission-pull-requests": "write"},
      f"the token asks for pull-requests write and nothing more, as main is the head and nothing is pushed (got {permissions})")
script = next((s for s in steps if "tools/ci/back-merge-pr.sh" in str(s.get("run", ""))), None)
check(script is not None, "a step runs tools/ci/back-merge-pr.sh")
env = (script or {}).get("env") or {}
token_id = (token or {}).get("id", "")
check(bool(token_id) and env.get("GH_TOKEN") == "${{ steps.%s.outputs.token }}" % token_id,
      "the script's gh uses the App token, so the checks run on the PR it opens")
check(env.get("TAGS") == "${{ needs.plan.outputs.tags }}", "the script gets the release tags from the plan job")
sys.exit(1 if failures else 0)
PY
fi

exit $((failures > 0))
