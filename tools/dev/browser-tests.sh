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
# the flow's default. FITLIFE_MEDLEM_PASSWORD is the demo password when your .env differs; the flow reads it.
# Chromium install: playwright.ps1 with pwsh, which is the Playwright .NET docs' route
# (`pwsh bin/Debug/netX/playwright.ps1 install chromium`); without pwsh, the Microsoft.Playwright.CLI dotnet tool
# and its `playwright install chromium` (the docs say to install PowerShell instead, and Microsoft marked the tool
# deprecated on NuGet). The install is checked with `install --list` and skipped when the Chromium revision in the
# build's browsers.json is already there. DOTNET, DOCKER, GIT, PWSH and PLAYWRIGHT name the commands (default
# dotnet, docker, git, pwsh, playwright); the tests use them. Tests: tools/dev/browser-tests.test.sh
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
  local compose_dir=$root/deploy/compose project_name=
  if [ "$offset" -ne 0 ]; then
    project_name=fitlife-browser-tests
  fi
  if [ ! -f "$compose_dir/.env" ]; then
    if ! cp "$compose_dir/.env.example" "$compose_dir/.env"; then
      echo "error: cannot create $compose_dir/.env from .env.example." >&2
      return 1
    fi
    echo "Created $compose_dir/.env from .env.example (made-up passwords)."
  fi
  if ! command -v "$docker_cmd" >/dev/null 2>&1; then
    echo "error: docker not found: put it on the PATH, or set DOCKER." >&2
    return 1
  fi
  echo "The stack at $base_url does not answer; starting it (PORT_OFFSET=$offset)."
  if [ -n "$project_name" ]; then
    (cd "$compose_dir" && PORT_OFFSET=$offset . ./ports.sh && "$docker_cmd" compose -p "$project_name" up -d --wait)
  else
    (cd "$compose_dir" && PORT_OFFSET=$offset . ./ports.sh && "$docker_cmd" compose up -d --wait)
  fi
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
revision=
browsers_json=$(dirname "$ps1")/.playwright/package/browsers.json
if [ -f "$browsers_json" ]; then
  revision=$(sed -n '/"name": "chromium",/,/}/p' "$browsers_json" | sed -n 's/.*"revision": "\([0-9][0-9]*\)".*/\1/p' | head -n 1)
fi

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
if [ -n "$pwsh_cmd" ] && command -v "$pwsh_cmd" >/dev/null 2>&1; then
  use_pwsh=1
fi

already=0
if [ -n "$revision" ]; then
  if [ "$use_pwsh" -eq 1 ]; then
    installed "$pwsh_cmd" "$ps1" && already=1
  elif command -v "$playwright_cmd" >/dev/null 2>&1; then
    installed "$playwright_cmd" && already=1
  fi
fi

if [ "$already" -eq 1 ]; then
  echo "Chromium $revision is already installed."
elif [ "$use_pwsh" -eq 1 ]; then
  echo "Installing Chromium with pwsh ($ps1)."
  if ! (cd "$project" && "$pwsh_cmd" "$ps1" install chromium); then
    echo "error: pwsh couldn't install Chromium." >&2
    exit 1
  fi
else
  echo "pwsh not found; installing Chromium with the Microsoft.Playwright.CLI dotnet tool."
  if ! "$dotnet_cmd" tool install --global Microsoft.Playwright.CLI; then
    echo "error: could not install the Microsoft.Playwright.CLI dotnet tool." >&2
    exit 1
  fi
  # WSL runs a Windows dotnet.exe's tool as playwright.exe, which bash only finds with its extension.
  if ! command -v "$playwright_cmd" >/dev/null 2>&1 && [ "$playwright_cmd" = playwright ] && command -v playwright.exe >/dev/null 2>&1; then
    playwright_cmd=playwright.exe
  fi
  if ! (cd "$project" && "$playwright_cmd" install chromium); then
    echo "error: playwright couldn't install Chromium; add its tools folder to the PATH." >&2
    exit 1
  fi
fi

if [ "$headed" -eq 1 ]; then
  echo "Running the browser tests with FITLIFE_BROWSER_TESTS=1 and HEADED=1."
  if ! (cd "$root" && FITLIFE_BROWSER_TESTS=1 HEADED=1 "$dotnet_cmd" test "$project_rel" -c Release --no-build); then
    exit 1
  fi
else
  echo "Running the browser tests with FITLIFE_BROWSER_TESTS=1."
  if ! (cd "$root" && FITLIFE_BROWSER_TESTS=1 "$dotnet_cmd" test "$project_rel" -c Release --no-build); then
    exit 1
  fi
fi
