#!/usr/bin/env bash
# The python3 guard of the tests that run python3 (#950): when python3 doesn't run (on Windows often the Microsoft Store
# alias, which prints "Python was not found …" and exits 49), each suite says in one line that it needs python3 and how
# to get it. It skips on a laptop and fails in CI (CI=true, set by GitHub Actions), as the PyYAML guard does (#449), so
# a missing python3 can't turn ci-scripts green while the tests test nothing.
# A python3 shim on PATH plays the Store alias; a second one plays a python3 that runs.
# Usage: tools/ci/python3-guard.test.sh   (from anywhere in the repo; exit 0 = all pass)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

root=$(git -C "$(dirname "$0")" rev-parse --show-toplevel) || exit 2
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
mkdir -p "$work/alias" "$work/runs"
printf '#!/usr/bin/env bash\necho "Python was not found; run without arguments to install from the Microsoft Store" >&2\nexit 49\n' > "$work/alias/python3"
printf '#!/usr/bin/env bash\n[ "$*" = "-c print(1)" ] && { echo 1; exit 0; }\nexit 3\n' > "$work/runs/python3"
chmod +x "$work/alias/python3" "$work/runs/python3"

failures=0
# expect <case> <want exit> <want output pattern> <CI value or "unset"> <shim dir> <command...>
expect() {
  local name=$1 want=$2 pattern=$3 ci=$4 shims=$5 out code
  shift 5
  if [ "$ci" = unset ]; then
    out=$(env -u CI -u TEST_REPORT_RAW PATH="$shims:$PATH" "$@" 2>&1)
  else
    out=$(env -u TEST_REPORT_RAW CI="$ci" PATH="$shims:$PATH" "$@" 2>&1)
  fi
  code=$?
  if [ "$code" -eq "$want" ] && grep -qE -- "$pattern" <<<"$out"; then
    echo "PASS  $name"
  else
    echo "FAIL  $name (want exit $want and output matching: $pattern; got exit $code)"
    test_report_tail out "$out"
    failures=$((failures + 1))
  fi
}

# The suites that run python3 for their cases, as in tools/ci/*.test.sh. The PyYAML-guarded ones are in pyyaml-guard.test.sh
suites=(
  tools/ci/azure-power-workflow.test.sh
  tools/ci/azure-sweep-workflow.test.sh
  tools/ci/browser-tests-workflow.test.sh
  tools/ci/compose-azure-env.test.sh
  tools/ci/dependency-review-workflow.test.sh
  tools/ci/deploy-workflow.test.sh
  tools/ci/develop-images-workflow.test.sh
  tools/ci/milestone-acceptance-workflow.test.sh
  tools/ci/postman-azure-environment.test.sh
  tools/ci/reports-pages.test.sh
)
hint='needs python3, which does not run here.*turn off the Microsoft Store alias'
for suite in "${suites[@]}"; do
  expect "$suite with the Store alias in CI: fails in one line that names python3" 1 "^FAIL  $(basename "$suite") $hint" true "$work/alias" "$root/$suite"
  expect "$suite with the Store alias on a laptop: skips in one line that names python3" 0 "^SKIP: $(basename "$suite") $hint" unset "$work/alias" "$root/$suite"
done

# A python3 that runs: the guard lets the suite go on
guard=". '$root/tools/ci/test-report.sh'; out=\$(test_report_needs_python3) && [ -z \"\$out\" ] && echo went-on"
expect "a python3 that runs in CI: the suite goes on, and the guard prints nothing" 0 '^went-on$' true "$work/runs" env TEST_REPORT_RAW=1 bash -c "$guard"
expect "a python3 that runs on a laptop: the suite goes on, and the guard prints nothing" 0 '^went-on$' unset "$work/runs" env TEST_REPORT_RAW=1 bash -c "$guard"

[ "$failures" -eq 0 ] || exit 1
