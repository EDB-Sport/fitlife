#!/usr/bin/env bash
# Tests for tools/dev/browser-tests.sh (issue #763). Fake git, curl, docker, dotnet, pwsh and playwright
# log their calls and answer from a fixture repository in a temp directory, so no case needs Docker, .NET or a
# browser: the fake dotnet build writes the playwright.ps1 and browsers.json the real build produces.
# Usage: tools/dev/browser-tests.test.sh   (from anywhere in the repo; VERBOSE=1 for the PASS lines; exit 0 = all cases pass)
. "$(dirname "${BASH_SOURCE[0]}")/../ci/test-report.sh"
set -uo pipefail

root=$(git -C "$(dirname "$0")" rev-parse --show-toplevel) || exit 2
script="$root/tools/dev/browser-tests.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
failures=0
mkdir -p "$work/bin"

# Fake git: the fixture repository is $FAKE_DIR/repo.
cat >"$work/bin/git" <<'FAKE'
#!/usr/bin/env bash
echo "git $*" >>"$CALLS"
case " $* " in
  *" rev-parse --show-toplevel "*) echo "$FAKE_DIR/repo" ;;
esac
exit 0
FAKE

# Fake curl: answers only once the fake docker has brought the stack up ($FAKE_DIR/stack-up), as `curl -f` fails.
cat >"$work/bin/curl" <<'FAKE'
#!/usr/bin/env bash
echo "curl $*" >>"$CALLS"
[ -f "$FAKE_DIR/stack-up" ] && exit 0
exit 22
FAKE

# Fake docker: logs the folder and the gateway port ports.sh exported (the port offset's effect); `compose up`
# brings the stack up unless FAKE_UP_FAILS=1, and leaves it down when FAKE_UP_NO_HEALTH=1.
cat >"$work/bin/docker" <<'FAKE'
#!/usr/bin/env bash
echo "docker $* (in ${PWD##*/}) GATEWAY_PORT=${GATEWAY_PORT:-}" >>"$CALLS"
case " $* " in
  *" up "*)
    [ "${FAKE_UP_FAILS:-0}" = 1 ] && exit 1
    [ "${FAKE_UP_NO_HEALTH:-0}" = 1 ] || : >"$FAKE_DIR/stack-up"
    ;;
esac
exit 0
FAKE

# Fake dotnet: `build` writes the Playwright files the build produces (playwright.ps1 and the driver's browsers.json
# with Chromium revision 1255); `test` exits FAKE_TEST_EXIT; `tool install` fails when FAKE_TOOL_FAILS=1.
# Every call logs the gate, headed and base-URL variables the script passes to the test run.
cat >"$work/bin/dotnet" <<'FAKE'
#!/usr/bin/env bash
echo "dotnet $* (in ${PWD##*/}) FITLIFE_BROWSER_TESTS=${FITLIFE_BROWSER_TESTS:-} HEADED=${HEADED:-} FITLIFE_BASE_URL=${FITLIFE_BASE_URL:-}" >>"$CALLS"
case " $* " in
  *" build "*)
    [ "${FAKE_BUILD_FAILS:-0}" = 1 ] && exit 1
    out="$FAKE_DIR/repo/tests/MemberPortal.Browser.Tests/bin/Release/net10.0"
    mkdir -p "$out/.playwright/package"
    : >"$out/playwright.ps1"
    cat >"$out/.playwright/package/browsers.json" <<'JSON'
{
  "browsers": [
    {
      "name": "chromium",
      "revision": "1255",
      "installByDefault": true
    },
    {
      "name": "chromium-headless-shell",
      "revision": "1255",
      "installByDefault": true
    }
  ]
}
JSON
    ;;
  *" tool install "*)
    [ "${FAKE_TOOL_FAILS:-0}" = 1 ] && exit 1
    ;;
  *" test "*)
    exit "${FAKE_TEST_EXIT:-0}"
    ;;
esac
exit 0
FAKE

# Fake pwsh and playwright: `install --list` lists Chromium 1255 when FAKE_CHROMIUM_INSTALLED=1.
for tool in pwsh playwright; do
  cat >"$work/bin/$tool" <<'FAKE'
#!/usr/bin/env bash
echo "$(basename "$0") $* (in ${PWD##*/})" >>"$CALLS"
case " $* " in
  *" install --list "*)
    [ "${FAKE_CHROMIUM_INSTALLED:-0}" = 1 ] && echo "    $FAKE_DIR/ms-playwright/chromium-1255/chrome-linux/chrome"
    ;;
esac
exit 0
FAKE
done
chmod +x "$work/bin/git" "$work/bin/curl" "$work/bin/docker" "$work/bin/dotnet" "$work/bin/pwsh" "$work/bin/playwright"

# A second bin folder for the WSL case: a Windows dotnet.exe installs the tool as playwright.exe, and bash finds
# it only with the extension. It has no `playwright`, and playwright.exe is the same fake.
mkdir -p "$work/exe-bin"
for tool in git curl docker dotnet; do ln -s "$work/bin/$tool" "$work/exe-bin/$tool"; done
cp "$work/bin/playwright" "$work/exe-bin/playwright.exe"
chmod +x "$work/exe-bin/playwright.exe"

export FAKE_CHROMIUM_INSTALLED=0 FAKE_BUILD_FAILS=0 FAKE_TEST_EXIT=0 FAKE_UP_FAILS=0 FAKE_UP_NO_HEALTH=0 FAKE_TOOL_FAILS=0

# new_case: a fresh fixture repository with the compose folder, the test project and the stack answering.
new_case() {
  fx=$(mktemp -d "$work/case.XXXXXX")
  mkdir -p "$fx/repo/deploy/compose" "$fx/repo/tests/MemberPortal.Browser.Tests"
  printf 'DEMO_MEDLEM_PASSWORD=change-me-demo-medlem\n' >"$fx/repo/deploy/compose/.env.example"
  printf 'PORT_OFFSET=${PORT_OFFSET:-0}\nexport GATEWAY_PORT=$((8080 + PORT_OFFSET))\n' >"$fx/repo/deploy/compose/ports.sh"
  : >"$fx/repo/tests/MemberPortal.Browser.Tests/MemberPortal.Browser.Tests.csproj"
  : >"$fx/stack-up"
  pwsh_cmd="$work/bin/pwsh"
  playwright_cmd="$work/bin/playwright"
  bin_path="$work/bin"
  FAKE_CHROMIUM_INSTALLED=0
  FAKE_BUILD_FAILS=0
  FAKE_TEST_EXIT=0
  FAKE_UP_FAILS=0
  FAKE_UP_NO_HEALTH=0
  FAKE_TOOL_FAILS=0
}

# run [args...]: runs the script with the fakes; sets out, status and calls
run() {
  : >"$fx/calls"
  out=$(cd "$fx/repo" && PATH="$bin_path:$PATH" FAKE_DIR="$fx" CALLS="$fx/calls" \
    DOTNET="$work/bin/dotnet" DOCKER="$work/bin/docker" GIT="$work/bin/git" \
    PWSH="$pwsh_cmd" PLAYWRIGHT="$playwright_cmd" \
    "$script" "$@" 2>&1)
  status=$?
  calls=$(cat "$fx/calls")
}

check() { # check <description> <command...>
  if "${@:2}"; then
    echo "PASS  $1"
  else
    echo "FAIL  $1"
    sed 's/^/      out: /' <<<"$out"
    sed 's/^/      call: /' <<<"$calls"
    failures=$((failures + 1))
  fi
}
has() { grep -qF -- "$1" <<<"$out"; }
has_call() { grep -qF -- "$1" <<<"$calls"; }
no_call() { ! grep -qF -- "$1" <<<"$calls"; }
call_count() { [ "$(grep -cF -- "$1" <<<"$calls")" -eq "$2" ]; }
line_of() { grep -nF -m1 -- "$1" <<<"$calls" | cut -d: -f1; }
before() { local a b; a=$(line_of "$1"); b=$(line_of "$2"); [ -n "$a" ] && [ -n "$b" ] && [ "$a" -lt "$b" ]; }

# 1. The stack answers and pwsh exists: build, the pwsh install route, then the test run with the gate on.
new_case
project="$fx/repo/tests/MemberPortal.Browser.Tests"
run
check "the stack answers: exit 0" test "$status" = 0
check "asks http://localhost:8080/health with curl -f" has_call "curl -f --silent --show-error http://localhost:8080/health"
check "doesn't start the stack when it answers" no_call "docker"
check "builds the test project in Release" has_call "dotnet build tests/MemberPortal.Browser.Tests -c Release (in repo)"
check "checks for Chromium with playwright.ps1 install --list" has_call "pwsh $project/bin/Release/net10.0/playwright.ps1 install --list"
check "installs Chromium with playwright.ps1, not every browser" has_call "pwsh $project/bin/Release/net10.0/playwright.ps1 install chromium"
check "prints the pwsh route it used" has "pwsh"
check "builds before it installs Chromium" before "dotnet build" "install chromium"
check "installs Chromium before the test run" before "install chromium" "dotnet test"
check "runs the test project in Release without a second build" has_call "dotnet test tests/MemberPortal.Browser.Tests -c Release --no-build (in repo)"
check "the test run has the gate on" has_call "FITLIFE_BROWSER_TESTS=1"
check "the test run isn't headed" no_call "HEADED=1"

# 2. The stack doesn't answer: compose starts it in deploy/compose, then the script goes on.
new_case
project="$fx/repo/tests/MemberPortal.Browser.Tests"
rm "$fx/stack-up"
run
check "a stack that doesn't answer: exit 0" test "$status" = 0
check "starts the stack with up -d --wait in deploy/compose, gateway port 8080" has_call "docker compose up -d --wait (in compose) GATEWAY_PORT=8080"
check "creates deploy/compose/.env from .env.example" test -f "$fx/repo/deploy/compose/.env"
check "asks health again after the stack starts" call_count "curl -f --silent --show-error http://localhost:8080/health" 2
check "builds only after the stack is up" before "docker compose up" "dotnet build"

# 3. FITLIFE_BASE_URL points at a second stack: PORT_OFFSET=100, gateway 8180, its own compose project.
new_case
project="$fx/repo/tests/MemberPortal.Browser.Tests"
rm "$fx/stack-up"
FITLIFE_BASE_URL=http://localhost:8180 run
check "a second stack: exit 0" test "$status" = 0
check "asks health at the second stack's gateway" has_call "curl -f --silent --show-error http://localhost:8180/health"
check "starts the second stack with PORT_OFFSET=100 (gateway 8180) under its own project name" has_call "docker compose -p fitlife-browser-tests up -d --wait (in compose) GATEWAY_PORT=8180"
check "the test run reads the same gateway" has_call "FITLIFE_BASE_URL=http://localhost:8180"

# 4. No pwsh: the Microsoft.Playwright.CLI dotnet tool installs Chromium, and the script says so.
new_case
project="$fx/repo/tests/MemberPortal.Browser.Tests"
pwsh_cmd=
run
check "no pwsh: exit 0" test "$status" = 0
check "no pwsh: installs the Microsoft.Playwright.CLI dotnet tool" has_call "dotnet tool install --global Microsoft.Playwright.CLI"
check "no pwsh: runs playwright install chromium from the test project" has_call "playwright install chromium (in MemberPortal.Browser.Tests)"
check "no pwsh: prints the route it used" has "Microsoft.Playwright.CLI"
check "no pwsh: doesn't call pwsh" no_call "pwsh"

# 4b. WSL with a Windows dotnet.exe: the tool lands as playwright.exe, which bash finds only with its extension.
new_case
project="$fx/repo/tests/MemberPortal.Browser.Tests"
pwsh_cmd=
playwright_cmd=
bin_path="$work/exe-bin"
run
check "WSL: exit 0" test "$status" = 0
check "WSL: runs playwright.exe install chromium from the test project" has_call "playwright.exe install chromium (in MemberPortal.Browser.Tests)"

# 5. Chromium is installed: the install is skipped, the list check proves it.
new_case
project="$fx/repo/tests/MemberPortal.Browser.Tests"
FAKE_CHROMIUM_INSTALLED=1
run
check "an installed Chromium isn't installed again" no_call "install chromium"
check "the list check asks the driver" has_call "install --list"
check "it says Chromium is already installed" has "already installed"

# 6. --headed shows the browser: HEADED=1 for the test run.
new_case
project="$fx/repo/tests/MemberPortal.Browser.Tests"
run --headed
check "--headed: exit 0" test "$status" = 0
check "--headed sets HEADED=1 for the test run" has_call "HEADED=1"

# 7. A failed build stops before the install and the test run.
new_case
project="$fx/repo/tests/MemberPortal.Browser.Tests"
FAKE_BUILD_FAILS=1
run
check "a failed build fails the run" test "$status" != 0
check "a failed build installs nothing" no_call "install chromium"
check "a failed build runs no test" no_call "dotnet test"

# 8. A failing test run fails the script.
new_case
project="$fx/repo/tests/MemberPortal.Browser.Tests"
FAKE_TEST_EXIT=1
run
check "a failing test run fails the script" test "$status" != 0

# 9. A stack that doesn't start, or doesn't answer after starting, stops before the build.
new_case
project="$fx/repo/tests/MemberPortal.Browser.Tests"
rm "$fx/stack-up"
FAKE_UP_FAILS=1
run
check "a stack that doesn't start fails the run" test "$status" != 0
check "a stack that doesn't start runs no build" no_call "dotnet build"

new_case
project="$fx/repo/tests/MemberPortal.Browser.Tests"
rm "$fx/stack-up"
FAKE_UP_NO_HEALTH=1
run
check "a stack that doesn't answer after starting fails the run" test "$status" != 0
check "a stack that doesn't answer after starting runs no build" no_call "dotnet build"

# 10. A failed tool install stops before the install command.
new_case
project="$fx/repo/tests/MemberPortal.Browser.Tests"
pwsh_cmd=
FAKE_TOOL_FAILS=1
run
check "a failed tool install fails the run" test "$status" != 0
check "a failed tool install runs no browser install" no_call "playwright install chromium"

# 11. Usage.
new_case
project="$fx/repo/tests/MemberPortal.Browser.Tests"
run --bogus
check "an unknown argument: usage and exit 2" test "$status" = 2
check "an unknown argument runs nothing" no_call "dotnet"

# 12. The script stays on request: check.sh doesn't call it.
out=
calls=
check "tools/dev/check.sh doesn't call the browser tests" bash -c '! grep -q browser-tests "$1"' _ "$root/tools/dev/check.sh"

exit $((failures > 0))
