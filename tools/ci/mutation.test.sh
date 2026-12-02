#!/usr/bin/env bash
# Tests for tools/ci/mutation.sh (issue #53). Each case copies the repo into a throwaway git repo,
# so the real Directory.Build.*, dotnet-tools.json and stryker-config.json (break threshold) apply.
# Needs the .NET SDK. Usage: FITLIFE_MUTATION=1 tools/ci/mutation.test.sh   (exit code 0 = every case passes)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

# Mutation testing is disabled for now (#385): each case restores and mutates a project, 2-15 min (#353).
# FITLIFE_MUTATION=1 is the one switch; ci.yml sets it on ci-scripts when the mutation job runs again (#461).
if [ "${FITLIFE_MUTATION:-}" != 1 ]; then
  echo "skipped: mutation testing is disabled. Set FITLIFE_MUTATION=1 to run these cases."
  exit 0
fi

root=$(cd "$(dirname "$0")/../.." && pwd)
script="$root/tools/ci/mutation.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
failures=0

# A copy of the tracked files as they are now, with FitLife.slnx replaced by a solution of a library and its test project, committed as the base.
setup_repo() {
  repo="$work/repo"
  rm -rf "$repo"
  mkdir -p "$repo"
  (cd "$root" && git ls-files -z | xargs -0 tar -cf - 2>/dev/null) | tar -xf - -C "$repo"
  cd "$repo" || exit 1
  mkdir -p src/MutationCheck tests/MutationCheck.Tests
  cat > src/MutationCheck/MutationCheck.csproj <<'EOF'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
  </PropertyGroup>
</Project>
EOF
  cat > tests/MutationCheck.Tests/MutationCheck.Tests.csproj <<'EOF'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="../../src/MutationCheck/MutationCheck.csproj" />
  </ItemGroup>
</Project>
EOF
  write_calculator ""
  write_tests ""
  # A solution of only these two projects, so Stryker's analysis and build don't grow with the number of services (#353).
  # stryker-config.json still names FitLife.slnx and still holds the break threshold.
  cat > FitLife.slnx <<'EOF'
<Solution>
  <Project Path="src/MutationCheck/MutationCheck.csproj" />
  <Project Path="tests/MutationCheck.Tests/MutationCheck.Tests.csproj" />
</Solution>
EOF
  # The lock files are committed, as in the repo. Otherwise Stryker sees changed files in a test project and tests every mutant.
  dotnet restore FitLife.slnx >/dev/null
  git init -q -b develop
  git -c user.name=test -c user.email=test@example.com add -A
  git -c user.name=test -c user.email=test@example.com commit -q -m base
  base=$(git rev-parse HEAD)
}

# write_calculator <extra members>
write_calculator() {
  cat > src/MutationCheck/Calculator.cs <<EOF
namespace MutationCheck;

/// <summary>Adds and subtracts numbers.</summary>
public static class Calculator
{
    /// <summary>Returns the sum of two numbers.</summary>
    /// <param name="left">The first number.</param>
    /// <param name="right">The second number.</param>
    /// <returns>The sum.</returns>
    public static int Add(int left, int right)
    {
        return left + right;
    }
$1
}
EOF
}

# write_tests <extra tests>
write_tests() {
  cat > tests/MutationCheck.Tests/CalculatorTests.cs <<EOF
namespace MutationCheck.Tests;

public class CalculatorTests
{
    [Test]
    public void Add_TwoNumbers_ReturnsSum()
    {
        Assert.That(Calculator.Add(2, 3), Is.EqualTo(5));
    }
$1
}
EOF
}

subtract='
    /// <summary>Returns the difference of two numbers.</summary>
    /// <param name="left">The first number.</param>
    /// <param name="right">The number to subtract.</param>
    /// <returns>The difference.</returns>
    public static int Subtract(int left, int right)
    {
        return left - right;
    }'

subtract_test='
    [Test]
    public void Subtract_TwoNumbers_ReturnsDifference()
    {
        Assert.That(Calculator.Subtract(5, 3), Is.EqualTo(2));
    }'

commit() {
  git -c user.name=test -c user.email=test@example.com commit -q -am "$1"
}

# expect_mutation <pass|fail> <description> [text the output must contain]
expect_mutation() {
  local out status
  out=$(SINCE="$base" "$script" 2>&1)
  status=$?
  if { { [ "$1" = pass ] && [ "$status" -eq 0 ]; } || { [ "$1" = fail ] && [ "$status" -ne 0 ]; }; } &&
     grep -qi "${3:-}" <<<"$out"; then
    pass "$2"
  else
    fail "$2: expected $1, got exit $status"
    tail -20 <<<"$out" | sed 's/^/      /'
  fi
}

# 0. The throwaway repo's solution lists only the two MutationCheck projects, so Stryker's build time doesn't
#    grow with the number of services (#353). The real stryker-config.json (break threshold) is still the one used.
setup_repo
listed=$(dotnet sln FitLife.slnx list | tail -n +3 | tr -d '\r' | tr '\\' '/' | sort | tr '\n' ' ')
want="src/MutationCheck/MutationCheck.csproj tests/MutationCheck.Tests/MutationCheck.Tests.csproj "
if [ "$listed" = "$want" ] && cmp -s stryker-config.json "$root/stryker-config.json"; then
  echo "PASS  the throwaway solution lists only the MutationCheck projects"
else
  echo "FAIL  the throwaway solution lists: $listed"
  failures=$((failures + 1))
fi

# 1. An untested line in the change leaves mutants alive, so the score is below the break threshold
setup_repo
write_calculator "$subtract"
commit "untested Subtract"
expect_mutation fail "a change with an untested line fails" "break threshold"

# 2. The same change with a test for it passes
setup_repo
write_calculator "$subtract"
write_tests "$subtract_test"
commit "Subtract with its test"
expect_mutation pass "a change with a test for it passes" "final mutation score is 100"

# 3. Only the changed files are mutated, and a change without C# files has nothing to mutate
setup_repo
echo "Docs only." >> README.md
commit "docs only"
expect_mutation pass "a change without C# files passes" "nothing to mutate"

# 3b. ConfigureAwait(false) -> true is an equivalent mutant: ASP.NET Core has no SynchronizationContext, so no
#     test can kill it (issue #270). A tested async method must score 100, not lose a point to it.
add_async='
    /// <summary>Returns the sum of two numbers, asynchronously.</summary>
    /// <param name="left">The first number.</param>
    /// <param name="right">The second number.</param>
    /// <returns>The sum.</returns>
    public static async Task<int> AddAsync(int left, int right)
    {
        return await Task.FromResult(left + right).ConfigureAwait(false);
    }'
add_async_test='
    [Test]
    public async Task AddAsync_TwoNumbers_ReturnsSum()
    {
        Assert.That(await Calculator.AddAsync(2, 3), Is.EqualTo(5));
    }'
setup_repo
write_calculator "$add_async"
write_tests "$add_async_test"
commit "AddAsync with its test"
expect_mutation pass "a ConfigureAwait(false) mutant isn't counted" "final mutation score is 100"

# 3c. The arithmetic mutant in Task.FromResult(left + right).ConfigureAwait(false) must still be counted (#322):
#     a test with a weak assertion leaves it alive. Ignoring the whole ConfigureAwait(...) call would hide it.
add_async_weak_test='
    [Test]
    public async Task AddAsync_TwoNumbers_ReturnsNonZero()
    {
        Assert.That(await Calculator.AddAsync(2, 3), Is.Not.EqualTo(0));
    }'
setup_repo
write_calculator "$add_async"
write_tests "$add_async_weak_test"
commit "AddAsync with a weak test"
expect_mutation fail "the arithmetic mutant inside ConfigureAwait is still counted" "break threshold"

# 3d. A comment-only or whitespace-only change to a .cs file mutates 0 mutants: Stryker isn't run (#382).
setup_repo
sed -i 's|Adds and subtracts numbers|Adds numbers|; s|^        return left + right;|            return left + right;|' src/MutationCheck/Calculator.cs
commit "comment and indentation only"
expect_mutation pass "a comment-only change mutates nothing" "nothing to mutate"

# 3e. Only the changed lines are mutated (#382): the base has an untested Subtract, so mutating the whole file
#     would fail the threshold. The non-ASCII comment checks that the span counts characters, not bytes.
setup_repo
write_calculator "$subtract"
sed -i '1i // æøåæøåæøåæøåæøåæøåæøåæøåæøåæøåæøåæøåæøåæøåæøåæøåæøåæøåæøåæøå — 𝔸𝔸𝔸𝔸𝔸𝔸𝔸𝔸𝔸𝔸' src/MutationCheck/Calculator.cs
commit "base with an untested Subtract"
base=$(git rev-parse HEAD)
sed -i 's|return left + right;|return right + left;|' src/MutationCheck/Calculator.cs
commit "change Add only"
expect_mutation pass "a one-method change leaves the other methods unmutated" "final mutation score is 100"

# 3f. A change that only removes lines is still a code change: the whole file is mutated, so the job doesn't skip it.
setup_repo
sed -i 's|^        return left + right;|        left += 0;\n        return left + right;|' src/MutationCheck/Calculator.cs
commit "base with an extra line"
base=$(git rev-parse HEAD)
sed -i '/left += 0;/d' src/MutationCheck/Calculator.cs
commit "remove the line"
expect_mutation pass "a change that only removes code is still mutated" "final mutation score is 100"

# 4. Without a base to compare with, the script refuses to run
cd "$work" || exit 1
if out=$(env -u SINCE "$script" 2>&1); then
  echo "FAIL  missing SINCE fails: it passed"
  failures=$((failures + 1))
else
  echo "PASS  missing SINCE fails"
fi

exit "$failures"
