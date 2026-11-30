#!/usr/bin/env bash
# Checks pr-labeler.yml (#823): it downloads tools/ci/pr-label.sh at the workflow's own commit, which always holds
# the script and is as trusted as the workflow. The PR's base commit can be older than the script (a 404). The
# workflow runs on pull_request_target, so it also never checks out PR code and only writes to pull requests.
# The download step runs here with a fake curl, which records the URL it was asked for.
# Usage: tools/ci/pr-labeler-workflow.test.sh   (from anywhere in the repo; exit 0 = all pass)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

cd "$(git -C "$(dirname "$0")" rev-parse --show-toplevel)" || exit 2

workflow=.github/workflows/pr-labeler.yml
[ -f "$workflow" ] || { echo "FAIL  $workflow is missing"; exit 1; }

failures=0
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

check() { # check <description> <command...>
  if "${@:2}"; then
    echo "PASS  $1"
  else
    echo "FAIL  $1"
    test_report_got "${@:2}"
    failures=$((failures + 1))
  fi
}

# The workflow without its comment lines.
code=$(grep -v '^[[:space:]]*#' "$workflow")

# The one-line `run:` that downloads the script.
download=$(sed -n -E 's/^[[:space:]]*(- )?run: (curl .*)$/\2/p' <<<"$code")
check "one step downloads the label script" test "$(grep -c '^curl ' <<<"$download")" = 1

cat >"$work/curl" <<'STUB'
#!/usr/bin/env bash
printf '%s\n' "$@" >"$CURL_ARGS"
STUB
chmod +x "$work/curl"

# The step runs as Actions would run it, with only the variables the runner sets. BASE_SHA stands for any commit
# taken from the PR event: it is not the workflow's commit.
env -i PATH="$work:$PATH" CURL_ARGS="$work/args" RUNNER_TEMP="$work" GITHUB_REPOSITORY=example/repo \
  GITHUB_WORKFLOW_SHA=workflow-commit BASE_SHA=pr-base-commit bash -e -c "$download" >/dev/null 2>&1
asked=$(grep '^https://' "$work/args" 2>/dev/null)

check "the script is downloaded at the workflow's own commit" \
  test "$asked" = "https://raw.githubusercontent.com/example/repo/workflow-commit/tools/ci/pr-label.sh"

lacks() { ! grep -qE -- "$1" <<<"$code"; }
check "no commit comes from the PR event" lacks 'pull_request\.(base|head)'
check "no step uses an action, so nothing checks out PR code" lacks '^[[:space:]]*(- )?uses:'

# Every permissions key in the file, with the indented lines under it.
permissions=$(awk '/^[[:space:]]*permissions:/ { print; on = 1; next } on && /^[[:space:]]/ { print; next } { on = 0 }' <<<"$code")
check "the only permission is pull-requests: write" \
  test "$permissions" = "$(printf 'permissions:\n  pull-requests: write')"

exit $((failures > 0))
