#!/usr/bin/env bash
# Every project compiles with the Release build of the team's analyzers, in any configuration (#619). dotnet format
# evaluates the projects in Debug and doesn't build the analyzers, while tools/dev/check.sh and CI build Release: with a
# Debug analyzer reference, format ran whatever Debug build a clone last made, e.g. TEAM010 from before #533. MSBuild is
# asked which Team.Analyzers.dll a project's compile gets (its Analyzer items after ResolveProjectReferences).
# Needs the .NET SDK of global.json. Usage: tools/ci/analyzer-release-build.test.sh   (from anywhere in the repo; exit 0 = all pass)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

cd "$(git -C "$(dirname "$0")" rev-parse --show-toplevel)" || exit 2
status=0

# One project per kind of consumer: a library, a service and a test project
projects=(
  libs/FitLife.Messaging/FitLife.Messaging.csproj
  src/BookingService/BookingService.csproj
  tests/BookingService.Tests/BookingService.Tests.csproj
)

for project in "${projects[@]}"; do
  for configuration in Debug Release; do
    output=$(dotnet msbuild "$project" -restore -nologo -p:Configuration="$configuration" \
      -t:ResolveProjectReferences -getItem:Analyzer 2>&1)
    # The path as JSON: Windows' backslashes come escaped (\\), so every run of slashes becomes one /
    analyzer=$(grep -o '"Identity": "[^"]*Team\.Analyzers\.dll"' <<<"$output" | sed -e 's/^"Identity": "//' -e 's/"$//' | tr '\\' '/' | tr -s '/')
    if grep -q '/Team\.Analyzers/bin/Release/' <<<"$analyzer"; then
      echo "PASS  $project ($configuration) compiles with the Release build of Team.Analyzers"
    else
      echo "FAIL  $project ($configuration) compiles with ${analyzer:-no Team.Analyzers.dll}, not the Release build"
      test_report_got dotnet msbuild "$project" -restore -p:Configuration="$configuration" -t:ResolveProjectReferences -getItem:Analyzer
      test_report_tail msbuild "$output"
      status=1
    fi
  done
done

exit "$status"
