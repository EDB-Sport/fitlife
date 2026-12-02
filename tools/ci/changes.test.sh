#!/usr/bin/env bash
# Tests of style_plan in tools/ci/changes.sh (issue #1034): ci.yml runs tools/ci/check-style-rules.sh when a file that
# decides the code style rules changes, or the script itself; any other change skips it.
# Usage: tools/ci/changes.test.sh   (exit 0 = every check passes)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

root="$(cd "$(dirname "$0")/../.." && pwd)"
failures=0

# expect_style_plan <description> <want: run|skip> <changed path>...
expect_style_plan() {
  local description=$1 want=$2 got
  shift 2
  got=$(cd "$root" && printf '%s\n' "$@" | bash -c '. tools/ci/changes.sh && style_plan' 2>&1)
  if [ "$got" = "$want" ]; then
    echo "PASS  $description"
  else
    echo "FAIL  $description"
    echo "  wanted: $want; got: $got"
    failures=$((failures + 1))
  fi
}

for path in .editorconfig .globalconfig Directory.Build.props Directory.Build.targets BannedSymbols.txt \
  tests/Directory.Build.props tests/Directory.Build.targets tools/ci/check-style-rules.sh; do
  expect_style_plan "$path runs the style rules check" run "$path"
done
expect_style_plan "C# code alone skips it" skip src/BookingService/Program.cs
expect_style_plan "a workflow or another CI script alone skips it" skip .github/workflows/ci.yml tools/ci/check-build-rules.sh
expect_style_plan "a name that only starts like a rule file skips it" skip .editorconfig.bak docs/BannedSymbols.txt.md
expect_style_plan "one rule file among other changes runs it" run src/A/B.cs .globalconfig README.md
expect_style_plan "an empty file list runs it (fail open, as tools/ci/dotnet-plan.sh)" run ""

exit $((failures > 0))
