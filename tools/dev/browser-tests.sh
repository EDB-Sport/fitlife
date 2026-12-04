#!/usr/bin/env bash
# Runs the member portal's browser tests locally, on request (issue #763): checks that the compose stack answers,
# starts it when it doesn't, builds tests/MemberPortal.Browser.Tests, installs Chromium when it is missing, and runs
# the project with FITLIFE_BROWSER_TESTS=1. Not part of tools/dev/check.sh or CI.
# Usage: tools/dev/browser-tests.sh [--headed]
#   exit 0  the browser tests passed; 1  a step failed; 2  usage
#   --headed  shows the browser window: HEADED=1 for the test run, as the Playwright .NET docs say
# FITLIFE_BASE_URL is the gateway (default http://localhost:8080). A second stack's gateway,
# http://localhost:8180 (PORT_OFFSET=100), starts under the project name fitlife-browser-tests with that offset;
# the default stack starts with the compose project's own name and offset 0, as tools/ci/api-tests.sh starts it.
# A missing deploy/compose/.env is created from .env.example (made-up passwords), so the demo account's password is
# the set-up's default, with a higher log-in burst than .env.example's because the flows log in more often (#964).
# FITLIFE_TRAENER_PASSWORD is the Træner demo account's password when your .env differs; the set-up reads it.
# Chromium install: the route must run on the platform of the dotnet in use (it asks `dotnet --info`), because the
# build's driver and the test host are that platform's. playwright.ps1 with a matching pwsh is the Playwright .NET
# docs' route (`pwsh bin/Debug/netX/playwright.ps1 install chromium`, from the project folder and with the ps1 path
# relative to it, since WSL interop passes arguments to Windows untranslated); the platforms can only differ on WSL,
# because Git Bash's `command -v` paths carry no .exe suffix, so the comparison runs only there. Without a pwsh, the
# Microsoft.Playwright.CLI dotnet tool and its `playwright install chromium` through the same dotnet (the docs say to
# install PowerShell instead, and Microsoft marked the tool deprecated on NuGet); a Windows build's tool lands as
# playwright.exe.
# The install is checked with `install --list` and skipped when the Chromium revision in the build's browsers.json is
# already there. On WSL a Windows process only gets the variables WSLENV names (Microsoft's docs): the test run shares
# FITLIFE_BROWSER_TESTS, HEADED, FITLIFE_BASE_URL and FITLIFE_TRAENER_PASSWORD, and a Windows docker.exe the
# ports.sh *_PORT exports. DOTNET, DOCKER, GIT, PWSH and PLAYWRIGHT name the commands (default dotnet, docker, git,
# pwsh, playwright); BROWSER_TESTS_WSL=1|0 overrides the WSL detection for the tests.
# Tests: tools/dev/browser-tests.test.sh
set -uo pipefail

git_cmd=${GIT:-git}
root=$("$git_cmd" -C "$(dirname "$0")" rev-parse --show-toplevel) || exit 2

headed=0
while [ $# -gt 0 ]; do
  case $1 in
    --headed) headed=1 ;;
    *)
      echo "usage: tools/dev/browser-tests.sh [--headed]" >&2
      exit 2
      ;;
  esac
  shift
done

dotnet_cmd=${DOTNET:-}
if [ -z "$dotnet_cmd" ]; then
  if command -v dotnet >/dev/null 2>&1; then
    dotnet_cmd=dotnet
  elif command -v dotnet.exe >/dev/null 2>&1; then
    dotnet_cmd=dotnet.exe
  elif [ -x "/mnt/c/Program Files/dotnet/dotnet.exe" ]; then
    dotnet_cmd="/mnt/c/Program Files/dotnet/dotnet.exe"
  else
    echo "dotnet not found: install the SDK in global.json, or set DOTNET" >&2
    exit 2
  fi
fi
docker_cmd=${DOCKER:-docker}
pwsh_cmd=${PWSH-pwsh}
playwright_cmd=${PLAYWRIGHT:-playwright}

# windows_command <command>: whether it runs as a Windows process through WSL's interop, where only the variables
# WSLENV names are passed to it. An *.exe name or a /mnt/... path is; Git Bash resolves plain names to paths without
# the suffix, so this is only a real answer on WSL.
windows_command() {
  local path
  path=$(command -v "$1" 2>/dev/null) || path=
  case $path in
    *.exe | *.EXE) return 0 ;;
    /mnt/*) return 0 ;;
  esac
  return 1
}

# wsl: whether a Windows process started here needs WSLENV (BROWSER_TESTS_WSL overrides the detection for the tests).
wsl=${BROWSER_TESTS_WSL-}
if [ -z "$wsl" ]; then
  wsl=0
  if [ -r /proc/version ] && grep -qi microsoft /proc/version 2>/dev/null; then wsl=1; fi
fi
# A relative path for dotnet, so a Windows dotnet.exe on WSL gets a path it understands; the absolute one for the
# files the shell reads.
project_rel=tests/MemberPortal.Browser.Tests
project=$root/$project_rel

base_url=${FITLIFE_BASE_URL:-http://localhost:8080}
base_url=${base_url%/}
authority=${base_url#*://}
authority=${authority%%/*}
host=${authority%%:*}
port=${authority##*:}
[ "$port" = "$authority" ] && port=
offset=0
case $host in
  localhost | 127.0.0.1)
    case $port in
      '' | *[!0-9]*) ;;
      *) if [ "$port" -ge 8080 ]; then offset=$((port - 8080)); fi ;;
    esac
    ;;
esac

health() { curl -f --silent --show-error "$base_url/health" >/dev/null 2>&1; }

# start_stack: brings the stack up with the offset the gateway's port implies, in deploy/compose as api-tests.sh does.
start_stack() {
  local compose_dir=$root/deploy/compose project_name='' share=''
  if [ "$offset" -ne 0 ]; then
    project_name=fitlife-browser-tests
  fi
  # A Windows docker.exe on WSL only gets the ports.sh *_PORT exports through WSLENV.
  if [ "$wsl" = 1 ] && windows_command "$docker_cmd"; then
    share="GATEWAY_PORT:MONGO_HOST_PORT:RABBITMQ_HOST_PORT:RABBITMQ_MANAGEMENT_HOST_PORT:VAULT_HOST_PORT:LOKI_HOST_PORT:MOCK_SERVER_HOST_PORT"
  fi
  # The flows log in once or twice each, and the whole suite sends about 15 log-ins through the portal in a minute: a
  # fast machine runs past .env.example's burst (10) and the gateway answers 429 (#964), so the .env this script
  # creates gets a higher burst. A person's own .env is left as it is.
  local ci_login_burst=40
  if [ ! -f "$compose_dir/.env" ]; then
    if ! grep -v '^LOGIN_RATE_BURST=' "$compose_dir/.env.example" > "$compose_dir/.env"; then
      echo "error: cannot create $compose_dir/.env from .env.example." >&2
      return 1
    fi
    printf '\nLOGIN_RATE_BURST=%s\n' "$ci_login_burst" >> "$compose_dir/.env"
    echo "Created $compose_dir/.env from .env.example (made-up passwords)."
  fi
  if ! command -v "$docker_cmd" >/dev/null 2>&1; then
    echo "error: docker not found: put it on the PATH, or set DOCKER." >&2
    return 1
  fi
  echo "The stack at $base_url does not answer; starting it (PORT_OFFSET=$offset)."
  (
    cd "$compose_dir" || exit 1
    if [ -n "$share" ]; then
      WSLENV="${WSLENV:+$WSLENV:}$share"
      export WSLENV
    fi
    PORT_OFFSET=$offset . ./ports.sh || exit 1
    if [ -n "$project_name" ]; then
      "$docker_cmd" compose -p "$project_name" up -d --wait
    else
      "$docker_cmd" compose up -d --wait
    fi
  )
}

if health; then
  echo "The stack answers at $base_url."
else
  if ! start_stack; then
    echo "error: the compose stack in $root/deploy/compose didn't start." >&2
    exit 1
  fi
  if ! health; then
    echo "error: the stack started but $base_url/health still doesn't answer." >&2
    exit 1
  fi
  echo "The stack answers at $base_url."
fi

echo "Building $project."
if ! (cd "$root" && "$dotnet_cmd" build "$project_rel" -c Release); then
  echo "error: the test project didn't build." >&2
  exit 1
fi

# The build copies playwright.ps1 and the driver's browsers.json into the output folder; the revision names the
# Chromium folder `install --list` shows, so the check is exact for the Playwright version this project uses.
ps1=
for candidate in "$project"/bin/Release/*/playwright.ps1; do
  if [ -f "$candidate" ]; then
    ps1=$candidate
    break
  fi
done
if [ -z "$ps1" ]; then
  echo "error: the build produced no playwright.ps1 under $project/bin/Release; is Microsoft.Playwright restored?" >&2
  exit 1
fi
# Both pwsh calls cd into $project, and a Windows pwsh started from WSL gets an absolute /mnt path untranslated,
# so they get the path relative to the project folder.
ps1_rel=${ps1#"$project"/}
revision=
browsers_json=$(dirname "$ps1")/.playwright/package/browsers.json
if [ -f "$browsers_json" ]; then
  revision=$(sed -n '/"name": "chromium",/,/}/p' "$browsers_json" | sed -n 's/.*"revision": "\([0-9][0-9]*\)".*/\1/p' | head -n 1)
fi

# The test host's platform decides which Chromium it uses: ask the dotnet in use (a shim named `dotnet` can hide a
# Windows dotnet.exe), and fall back to the driver folder the build copied (win32_x64, linux-x64, ...) when it can't
# say. A seat with both SDKs leaves both folders behind, so the folder alone is not exact.
rid=$(cd "$root" && "$dotnet_cmd" --info 2>/dev/null | sed -n 's/^ *RID: *//p' | head -n 1)
windows_driver=0
case $rid in
  win-*) windows_driver=1 ;;
  linux-* | osx-*) ;;
  *)
    for dir in "$(dirname "$ps1")"/.playwright/node/*; do
      if [ -d "$dir" ]; then
        case ${dir##*/} in win32_*) windows_driver=1 ;; esac
        break
      fi
    done
    ;;
esac

# installed <command...>: whether `install --list` names the Chromium revision this project needs.
installed() {
  local listed
  listed=$(cd "$project" && "$@" install --list 2>/dev/null) || listed=
  case $listed in
    *"chromium-$revision"*) return 0 ;;
  esac
  return 1
}

use_pwsh=0
pwsh_found=0
pwsh_windows=0
if [ -n "$pwsh_cmd" ] && command -v "$pwsh_cmd" >/dev/null 2>&1; then
  pwsh_found=1
  if windows_command "$pwsh_cmd"; then
    pwsh_windows=1
  fi
  # A pwsh on the other platform than the dotnet's installs the other platform's Chromium, so only a matching one
  # runs — but only WSL can have both platforms (Git Bash's plain names say nothing, and a native shell has one).
  if [ "$wsl" -eq 0 ] || [ "$pwsh_windows" -eq "$windows_driver" ]; then
    use_pwsh=1
  fi
fi
if [ "$use_pwsh" -eq 0 ] && [ "$windows_driver" -eq 1 ] && [ "$playwright_cmd" = playwright ]; then
  # A Windows build's tool lands as playwright.exe, which bash only finds with the extension.
  playwright_cmd=playwright.exe
fi

already=0
if [ -n "$revision" ]; then
  if [ "$use_pwsh" -eq 1 ]; then
    installed "$pwsh_cmd" "$ps1_rel" && already=1
  elif command -v "$playwright_cmd" >/dev/null 2>&1; then
    installed "$playwright_cmd" && already=1
  fi
fi

if [ "$already" -eq 1 ]; then
  echo "Chromium $revision is already installed."
elif [ "$use_pwsh" -eq 1 ]; then
  echo "Installing Chromium with pwsh ($ps1)."
  if ! (cd "$project" && "$pwsh_cmd" "$ps1_rel" install chromium); then
    echo "error: pwsh couldn't install Chromium." >&2
    exit 1
  fi
else
  if [ "$pwsh_found" -eq 1 ]; then
    echo "pwsh is not on the build's driver platform; installing Chromium with the Microsoft.Playwright.CLI dotnet tool."
  else
    echo "pwsh not found; installing Chromium with the Microsoft.Playwright.CLI dotnet tool."
  fi
  if ! "$dotnet_cmd" tool install --global Microsoft.Playwright.CLI; then
    echo "error: could not install the Microsoft.Playwright.CLI dotnet tool." >&2
    exit 1
  fi
  if ! (cd "$project" && "$playwright_cmd" install chromium); then
    echo "error: playwright couldn't install Chromium; add its tools folder to the PATH." >&2
    exit 1
  fi
fi

# A Windows test host started from WSL only gets the variables WSLENV names (Microsoft's docs): without them the gate
# never arrives and every flow is skipped, so the run would pass without testing anything.
run_env=(FITLIFE_BROWSER_TESTS=1)
if [ "$headed" -eq 1 ]; then
  run_env=(FITLIFE_BROWSER_TESTS=1 HEADED=1)
  echo "Running the browser tests with FITLIFE_BROWSER_TESTS=1 and HEADED=1."
else
  echo "Running the browser tests with FITLIFE_BROWSER_TESTS=1."
fi
if [ "$wsl" = 1 ] && [ "$windows_driver" -eq 1 ]; then
  run_env=(WSLENV="${WSLENV:+$WSLENV:}FITLIFE_BROWSER_TESTS:HEADED:FITLIFE_BASE_URL:FITLIFE_TRAENER_PASSWORD" "${run_env[@]}")
fi
if ! (cd "$root" && env "${run_env[@]}" "$dotnet_cmd" test "$project_rel" -c Release --no-build); then
  exit 1
fi
