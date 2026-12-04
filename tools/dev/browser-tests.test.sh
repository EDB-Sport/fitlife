#!/usr/bin/env bash
# Tests for tools/dev/browser-tests.sh (issue #763). Fake git, curl, docker, dotnet, pwsh and playwright
# log their calls and answer from a fixture repository in a temp directory, so no case needs Docker, .NET or a
# browser: the fake dotnet build writes the playwright.ps1, browsers.json and driver folder the real build produces,
# and every fake call logs WSLENV, so a case can prove what a Windows process on WSL would receive.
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

# Fake docker: logs the folder, the gateway port ports.sh exported (the port offset's effect) and WSLENV; `compose
# up` brings the stack up unless FAKE_UP_FAILS=1, and leaves it down when FAKE_UP_NO_HEALTH=1.
cat >"$work/bin/docker" <<'FAKE'
#!/usr/bin/env bash
echo "docker $* (in ${PWD##*/}) GATEWAY_PORT=${GATEWAY_PORT:-} WSLENV=${WSLENV:-}" >>"$CALLS"
case " $* " in
  *" up "*)
    [ "${FAKE_UP_FAILS:-0}" = 1 ] && exit 1
    [ "${FAKE_UP_NO_HEALTH:-0}" = 1 ] || : >"$FAKE_DIR/stack-up"
    ;;
esac
exit 0
FAKE

# Fake dotnet: `--info` prints the host RID FAKE_DOTNET_RID names (win-x64 for a Windows dotnet.exe); `build` writes
# the Playwright files the build produces (playwright.ps1, the driver's browsers.json with Chromium revision 1255, and
# the driver's node folder for the platform FAKE_DRIVER_PLATFORM names, win32_x64 for a Windows dotnet.exe); `test`
# exits FAKE_TEST_EXIT; `tool install` fails when FAKE_TOOL_FAILS=1.
# Every call logs the gate, headed and base-URL variables the script passes to the test run, and WSLENV.
cat >"$work/bin/dotnet" <<'FAKE'
#!/usr/bin/env bash
echo "dotnet $* (in ${PWD##*/}) FITLIFE_BROWSER_TESTS=${FITLIFE_BROWSER_TESTS:-} HEADED=${HEADED:-} FITLIFE_BASE_URL=${FITLIFE_BASE_URL:-} WSLENV=${WSLENV:-}" >>"$CALLS"
case " $* " in
  *" --info "*)
    echo "RID: ${FAKE_DOTNET_RID:-linux-x64}"
    ;;
  *" build "*)
    [ "${FAKE_BUILD_FAILS:-0}" = 1 ] && exit 1
    out="$FAKE_DIR/repo/tests/MemberPortal.Browser.Tests/bin/Release/net10.0"
    mkdir -p "$out/.playwright/package" "$out/.playwright/node/${FAKE_DRIVER_PLATFORM:-linux-x64}"
    : >"$out/playwright.ps1"
    : >"$out/.playwright/node/${FAKE_DRIVER_PLATFORM:-linux-x64}/node"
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

# A second bin folder with the same fakes under Windows names: the script treats an *.exe command as a Windows process
# (dotnet.exe, docker.exe, pwsh.exe), and a Windows dotnet.exe installs the tool as playwright.exe, which bash only
# finds with its extension. This folder has no `playwright`; playwright.exe is the same fake.
mkdir -p "$work/exe-bin"
for tool in git curl; do cp "$work/bin/$tool" "$work/exe-bin/$tool"; done
for tool in docker dotnet pwsh playwright; do cp "$work/bin/$tool" "$work/exe-bin/$tool.exe"; done
chmod +x "$work/exe-bin/"*

export FAKE_CHROMIUM_INSTALLED=0 FAKE_BUILD_FAILS=0 FAKE_TEST_EXIT=0 FAKE_UP_FAILS=0 FAKE_UP_NO_HEALTH=0 FAKE_TOOL_FAILS=0

# new_case: a fresh fixture repository with the compose folder, the test project and the stack answering.
new_case() {
  fx=$(mktemp -d "$work/case.XXXXXX")
  mkdir -p "$fx/repo/deploy/compose" "$fx/repo/tests/MemberPortal.Browser.Tests"
  printf 'DEMO_MEDLEM_PASSWORD=change-me-demo-medlem\n' >"$fx/repo/deploy/compose/.env.example"
  printf 'PORT_OFFSET=${PORT_OFFSET:-0}\nexport GATEWAY_PORT=$((8080 + PORT_OFFSET))\n' >"$fx/repo/deploy/compose/ports.sh"
  : >"$fx/repo/tests/MemberPortal.Browser.Tests/MemberPortal.Browser.Tests.csproj"
  : >"$fx/stack-up"
  dotnet_cmd="$work/bin/dotnet"
  docker_cmd="$work/bin/docker"
  pwsh_cmd="$work/bin/pwsh"
  playwright_cmd="$work/bin/playwright"
  bin_path="$work/bin"
  dotnet_rid=linux-x64
  driver_platform=linux-x64
  CASE_WSL=0
  CASE_WSLENV=
  FAKE_CHROMIUM_INSTALLED=0
  FAKE_BUILD_FAILS=0
  FAKE_TEST_EXIT=0
  FAKE_UP_FAILS=0
  FAKE_UP_NO_HEALTH=0
  FAKE_TOOL_FAILS=0
}

# run [args...]: runs the script with the fakes; sets out, status and calls. CASE_WSL is what the script is told
# about WSL (it would be 1 on a WSL seat), CASE_WSLENV what the shell already shares, dotnet_rid the RID the fake
# dotnet reports (win-x64 for a Windows dotnet.exe), and driver_platform the driver platform the fake build writes.
run() {
  : >"$fx/calls"
  out=$(cd "$fx/repo" && PATH="$bin_path:$PATH" FAKE_DIR="$fx" CALLS="$fx/calls" \
    FAKE_DOTNET_RID="$dotnet_rid" FAKE_DRIVER_PLATFORM="$driver_platform" \
    WSLENV="$CASE_WSLENV" BROWSER_TESTS_WSL="$CASE_WSL" \
    DOTNET="$dotnet_cmd" DOCKER="$docker_cmd" GIT="$work/bin/git" \
    PWSH="$pwsh_cmd" PLAYWRIGHT="$playwright_cmd" \
    "$script" "$@" 2>&1)
  status=$?
  calls=$(cat "$fx/calls")
}

# test_report_captured: what a red case shows under its FAIL line; the shared expect calls this hook (#1079 review).
test_report_captured() {
  test_report_tail out "${out-}"
  test_report_tail call "${calls-}"
}

has() { grep -qF -- "$1" <<<"$out"; }
has_call() { grep -qF -- "$1" <<<"$calls"; }
no_call() { ! grep -qF -- "$1" <<<"$calls"; }
call_count() { [ "$(grep -cF -- "$1" <<<"$calls")" -eq "$2" ]; }
line_of() { grep -nF -m1 -- "$1" <<<"$calls" | cut -d: -f1; }
before() { local a b; a=$(line_of "$1"); b=$(line_of "$2"); [ -n "$a" ] && [ -n "$b" ] && [ "$a" -lt "$b" ]; }

# 1. The stack answers and pwsh exists: build, the pwsh install route, then the test run with the gate on.
new_case
run
expect "the stack answers: exit 0" test "$status" = 0
expect "asks http://localhost:8080/health with curl -f" has_call "curl -f --silent --show-error http://localhost:8080/health"
expect "doesn't start the stack when it answers" no_call "docker"
expect "builds the test project in Release" has_call "dotnet build tests/MemberPortal.Browser.Tests -c Release (in repo)"
expect "checks for Chromium with playwright.ps1 install --list" has_call "pwsh bin/Release/net10.0/playwright.ps1 install --list"
expect "installs Chromium with playwright.ps1, not every browser" has_call "pwsh bin/Release/net10.0/playwright.ps1 install chromium"
expect "prints the pwsh route it used" has "pwsh"
expect "builds before it installs Chromium" before "dotnet build" "install chromium"
expect "installs Chromium before the test run" before "install chromium" "dotnet test"
expect "runs the test project in Release without a second build" has_call "dotnet test tests/MemberPortal.Browser.Tests -c Release --no-build (in repo)"
expect "the test run has the gate on" has_call "FITLIFE_BROWSER_TESTS=1"
expect "the test run isn't headed" no_call "HEADED=1"
expect "a native dotnet's test host needs no WSLENV" no_call "WSLENV=FITLIFE_BROWSER_TESTS"

# 2. The stack doesn't answer: compose starts it in deploy/compose, then the script goes on.
new_case
rm "$fx/stack-up"
run
expect "a stack that doesn't answer: exit 0" test "$status" = 0
expect "starts the stack with up -d --wait in deploy/compose, gateway port 8080" has_call "docker compose up -d --wait (in compose) GATEWAY_PORT=8080"
expect "creates deploy/compose/.env from .env.example" test -f "$fx/repo/deploy/compose/.env"
expect "the created .env raises LOGIN_RATE_BURST above .env.example's, so a fast suite's later log-ins aren't 429 (#964)" grep -qx 'LOGIN_RATE_BURST=40' "$fx/repo/deploy/compose/.env"
expect "asks health again after the stack starts" call_count "curl -f --silent --show-error http://localhost:8080/health" 2
expect "builds only after the stack is up" before "docker compose up" "dotnet build"

# 3. FITLIFE_BASE_URL points at a second stack: PORT_OFFSET=100, gateway 8180, its own compose project.
new_case
rm "$fx/stack-up"
FITLIFE_BASE_URL=http://localhost:8180 run
expect "a second stack: exit 0" test "$status" = 0
expect "asks health at the second stack's gateway" has_call "curl -f --silent --show-error http://localhost:8180/health"
expect "starts the second stack with PORT_OFFSET=100 (gateway 8180) under its own project name" has_call "docker compose -p fitlife-browser-tests up -d --wait (in compose) GATEWAY_PORT=8180"
expect "the test run reads the same gateway" has_call "FITLIFE_BASE_URL=http://localhost:8180"
expect "a native docker needs no WSLENV" no_call "WSLENV=GATEWAY_PORT"

# 3b. On WSL a Windows docker.exe gets the ports.sh exports through WSLENV; a Windows process doesn't inherit the
# Linux environment otherwise.
new_case
rm "$fx/stack-up"
docker_cmd="$work/exe-bin/docker.exe"
CASE_WSL=1
FITLIFE_BASE_URL=http://localhost:8180 run
expect "a Windows docker.exe on WSL: exit 0" test "$status" = 0
expect "a Windows docker.exe on WSL gets every port through WSLENV" has_call "docker compose -p fitlife-browser-tests up -d --wait (in compose) GATEWAY_PORT=8180 WSLENV=GATEWAY_PORT:MONGO_HOST_PORT:RABBITMQ_HOST_PORT:RABBITMQ_MANAGEMENT_HOST_PORT:VAULT_HOST_PORT:LOKI_HOST_PORT:MOCK_SERVER_HOST_PORT"
rm "$fx/stack-up"
CASE_WSLENV=KEEP_ME run
expect "the ports' WSLENV keeps what the shell already had" has_call "WSLENV=KEEP_ME:GATEWAY_PORT:MONGO_HOST_PORT:RABBITMQ_HOST_PORT:RABBITMQ_MANAGEMENT_HOST_PORT:VAULT_HOST_PORT:LOKI_HOST_PORT:MOCK_SERVER_HOST_PORT"

# 4. No pwsh: the Microsoft.Playwright.CLI dotnet tool installs Chromium, and the script says so.
new_case
pwsh_cmd=
run
expect "no pwsh: exit 0" test "$status" = 0
expect "no pwsh: installs the Microsoft.Playwright.CLI dotnet tool" has_call "dotnet tool install --global Microsoft.Playwright.CLI"
expect "no pwsh: runs playwright install chromium from the test project" has_call "playwright install chromium (in MemberPortal.Browser.Tests)"
expect "no pwsh: prints the route it used" has "Microsoft.Playwright.CLI"
expect "no pwsh: doesn't call pwsh" no_call "pwsh"

# 4b. WSL with a Windows dotnet.exe and a Linux pwsh: the build has the Windows driver, which the Linux pwsh can't
# install, so the CLI tool through dotnet.exe matches it (its tool lands as playwright.exe). The Windows test host
# gets the gate, HEADED and the stack's address and password through WSLENV, keeping what the shell already had.
new_case
pwsh_cmd="$work/bin/pwsh"
playwright_cmd=playwright
dotnet_cmd="$work/exe-bin/dotnet.exe"
bin_path="$work/exe-bin"
dotnet_rid=win-x64
driver_platform=win32_x64
CASE_WSL=1
run
expect "WSL: exit 0" test "$status" = 0
expect "WSL: installs the CLI tool through dotnet.exe, not the Linux pwsh" has_call "dotnet tool install --global Microsoft.Playwright.CLI"
expect "WSL: doesn't use the Linux pwsh for the Windows driver" no_call "pwsh bin/Release/net10.0/playwright.ps1"
expect "WSL: runs playwright.exe install chromium from the test project" has_call "playwright.exe install chromium (in MemberPortal.Browser.Tests)"
expect "WSL: names the test host's variables in WSLENV" has_call "dotnet test tests/MemberPortal.Browser.Tests -c Release --no-build (in repo) FITLIFE_BROWSER_TESTS=1 HEADED= FITLIFE_BASE_URL= WSLENV=FITLIFE_BROWSER_TESTS:HEADED:FITLIFE_BASE_URL:FITLIFE_TRAENER_PASSWORD"
CASE_WSLENV=KEEP_ME run
expect "WSL: the test host's WSLENV keeps what the shell already had" has_call "WSLENV=KEEP_ME:FITLIFE_BROWSER_TESTS:HEADED:FITLIFE_BASE_URL:FITLIFE_TRAENER_PASSWORD"

# 4c. WSL with a Windows dotnet.exe and a Windows pwsh: the pwsh matches the driver, so it installs.
new_case
pwsh_cmd="$work/exe-bin/pwsh.exe"
dotnet_cmd="$work/exe-bin/dotnet.exe"
bin_path="$work/exe-bin"
dotnet_rid=win-x64
driver_platform=win32_x64
CASE_WSL=1
run
expect "a Windows pwsh with a Windows dotnet: exit 0" test "$status" = 0
expect "a Windows pwsh with a Windows dotnet: installs with playwright.ps1" has_call "pwsh.exe bin/Release/net10.0/playwright.ps1 install chromium"
expect "a Windows pwsh with a Windows dotnet: no CLI tool" no_call "dotnet tool install"

# 4d. WSL with a Linux dotnet and a Windows pwsh.exe: the route follows the dotnet's platform, not the pwsh's
# name, so it uses the CLI tool through the Linux dotnet instead.
new_case
pwsh_cmd="$work/exe-bin/pwsh.exe"
CASE_WSL=1
run
expect "a Linux dotnet with a Windows pwsh: exit 0" test "$status" = 0
expect "a Linux dotnet with a Windows pwsh: doesn't use pwsh" no_call "pwsh.exe"
expect "a Linux dotnet with a Windows pwsh: installs with the CLI tool" has_call "dotnet tool install --global Microsoft.Playwright.CLI"

# 4e. Windows Git Bash (not WSL): `command -v` finds pwsh and dotnet without an .exe suffix, so their names can't
# tell the platform; only WSL needs the comparison, and the pwsh route installs with the ps1 path relative to the
# project, since WSL interop would pass an absolute /mnt path untranslated (this case is the Git Bash one: no WSL).
new_case
dotnet_rid=win-x64
driver_platform=win32_x64
run
expect "Git Bash with a Windows dotnet and pwsh: exit 0" test "$status" = 0
expect "Git Bash with a Windows dotnet and pwsh: installs with playwright.ps1, not the CLI" has_call "pwsh bin/Release/net10.0/playwright.ps1 install chromium"
expect "Git Bash with a Windows dotnet and pwsh: no CLI tool" no_call "dotnet tool install"

# 5. Chromium is installed: the install is skipped, the list check proves it.
new_case
FAKE_CHROMIUM_INSTALLED=1
run
expect "an installed Chromium isn't installed again" no_call "install chromium"
expect "the list check asks the driver" has_call "install --list"
expect "it says Chromium is already installed" has "already installed"

# 6. --headed shows the browser: HEADED=1 for the test run.
new_case
run --headed
expect "--headed: exit 0" test "$status" = 0
expect "--headed sets HEADED=1 for the test run" has_call "HEADED=1"

# 7. A failed build stops before the install and the test run.
new_case
FAKE_BUILD_FAILS=1
run
expect "a failed build fails the run" test "$status" != 0
expect "a failed build installs nothing" no_call "install chromium"
expect "a failed build runs no test" no_call "dotnet test"

# 8. A failing test run fails the script.
new_case
FAKE_TEST_EXIT=1
run
expect "a failing test run fails the script" test "$status" != 0

# 9. A stack that doesn't start, or doesn't answer after starting, stops before the build.
new_case
rm "$fx/stack-up"
FAKE_UP_FAILS=1
run
expect "a stack that doesn't start fails the run" test "$status" != 0
expect "a stack that doesn't start runs no build" no_call "dotnet build"

new_case
rm "$fx/stack-up"
FAKE_UP_NO_HEALTH=1
run
expect "a stack that doesn't answer after starting fails the run" test "$status" != 0
expect "a stack that doesn't answer after starting runs no build" no_call "dotnet build"

# 10. A failed tool install stops before the install command.
new_case
pwsh_cmd=
FAKE_TOOL_FAILS=1
run
expect "a failed tool install fails the run" test "$status" != 0
expect "a failed tool install runs no browser install" no_call "playwright install chromium"

# 11. Usage.
new_case
run --bogus
expect "an unknown argument: usage and exit 2" test "$status" = 2
expect "an unknown argument runs nothing" no_call "dotnet"

# 12. The script stays on request: check.sh doesn't call it.
out=
calls=
expect "tools/dev/check.sh doesn't call the browser tests" bash -c '! grep -q browser-tests "$1"' _ "$root/tools/dev/check.sh"

exit $((failures > 0))
