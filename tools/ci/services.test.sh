#!/usr/bin/env bash
# Tests for tools/ci/services.sh (issue #1262): the service names, tag prefixes and versions that prepare-release.sh,
# release-gate.sh, deploy-versions.sh and develop-plan.sh source. A change to services() fails here first.
# services() reads src/*/*.csproj relative to the working directory, so every case runs it in a throwaway tree.
# Needs only bash. Usage: tools/ci/services.test.sh
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
failures=0
tree=

# new_tree: a throwaway tree with src/, where services() reads src/*/*.csproj
new_tree() {
  tree=$(mktemp -d "$tmp/tree.XXXXXX")
  mkdir -p "$tree/src"
}

# project <dir> <csproj name> [<Version>]: one project file at src/<dir>/<csproj name>.csproj, with a <Version> element
# when one is given; without one it has another property, so the version is the only element missing
project() {
  mkdir -p "$tree/src/$1"
  if [ $# -ge 3 ]; then
    printf '<Project Sdk="Microsoft.NET.Sdk">\n  <PropertyGroup>\n    <Version>%s</Version>\n  </PropertyGroup>\n</Project>\n' "$3" >"$tree/src/$1/$2.csproj"
  else
    printf '<Project Sdk="Microsoft.NET.Sdk">\n  <PropertyGroup>\n    <TargetFramework>net10.0</TargetFramework>\n  </PropertyGroup>\n</Project>\n' >"$tree/src/$1/$2.csproj"
  fi
}

# services_in_tree: what services() prints when the release scripts run it from the throwaway tree
services_in_tree() { (cd "$tree" && . "$here/services.sh" && services); }

# expect_output <description> <expected output, all lines>: services() must succeed and print exactly that
expect_output() {
  local out status
  out=$(services_in_tree)
  status=$?
  if [ "$status" -eq 0 ] && [ "$out" = "$2" ]; then
    pass "$1"
  else
    fail "$1 (exit $status)"
    test_report_tail "expected" "$2"
    test_report_tail "got" "$out"
  fi
}

new_tree
project FooService FooService 1.2.3
expect_output "a service prints its name, its lower-case prefix and its version" "FooService fooservice 1.2.3"

new_tree
project MemberPortal.Web MemberPortal.Web 0.4.0
expect_output "a UI's prefix is its name in lower case without .web" "MemberPortal.Web memberportal 0.4.0"

new_tree
project NoVersion NoVersion
# NoVersion has no <Version>: the version is an empty third field, so the line ends with a space
expect_output "a project without <Version> prints the name and prefix with an empty version" "NoVersion noversion "

new_tree
project Dir Other 2.0.0
expect_output "a folder whose csproj has another name is skipped" ""

new_tree
project FooService FooService 1.2.3
project NoVersion NoVersion
project MemberPortal.Web MemberPortal.Web 0.4.0
project Dir Other 2.0.0
expect_output "a tree prints one line per src/<Name>/<Name>.csproj in name order, skipping the rest" "FooService fooservice 1.2.3
MemberPortal.Web memberportal 0.4.0
NoVersion noversion "

exit $((failures > 0))
