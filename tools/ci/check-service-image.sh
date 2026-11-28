#!/usr/bin/env bash
# Executable acceptance check for a service's Dockerfile (issue #93, docs/TECHNICAL_REFERENCE.md section 8):
# the image builds with the repo root as context, runs as a non-root user (#666), and the container answers
# /health with 200. A root image fails (#666), also under --build-only, so the PR image scan fails it.
# Usage: tools/ci/check-service-image.sh [--build-only] <Service> [KEY=VALUE ...]
#   e.g. tools/ci/check-service-image.sh BookingService
#        tools/ci/check-service-image.sh MembershipService Jwt__SigningKey=image-check-key-at-least-32-bytes-long
# Each KEY=VALUE is passed to the container with -e, for a service that needs a setting to start (#223).
# Use made-up test values only: in compose and Azure the real ones come from Vault.
# --build-only stops after the build and the user check and prints the tag as image=<tag>: the one build the PR
# image scan scans (#280, .github/workflows/image-scan.yml). It starts no service container, so settings aren't needed.
set -uo pipefail

usage="Usage: $0 [--build-only] <Service> [KEY=VALUE ...]"
build_only=false
if [ "${1:-}" = --build-only ]; then
  build_only=true
  shift
fi
service=${1:?$usage}
shift
env_args=()
for setting in "$@"; do
  if [[ "$setting" != ?*=* ]]; then
    echo "FAIL  '$setting' is not KEY=VALUE. $usage"
    exit 2
  fi
  env_args+=(-e "$setting")
done
root=$(cd "$(dirname "$0")/../.." && pwd)
image="fitlife-check/$(tr '[:upper:]' '[:lower:]' <<<"$service"):local"
container="fitlife-check-$$"

# The build's output is kept in a file: quiet when it works, the last 40 lines when it fails, so the
# compiler error is in the log (#423). -q would hide it: BuildKit then prints only "failed to solve".
build_log=$(mktemp)
trap 'docker rm -f "$container" >/dev/null 2>&1; rm -f "$build_log"' EXIT
if ! docker build --progress=plain -f "$root/src/$service/Dockerfile" -t "$image" "$root" >"$build_log" 2>&1; then
  echo "FAIL  docker build -f src/$service/Dockerfile . failed. The last 40 lines of its output:"
  tail -40 "$build_log"
  exit 1
fi
echo "PASS  the image builds with the repo root as context"

# A root image is more than the service needs (#666). The one-shot id -u starts no service, so --build-only
# keeps its settings rule and the PR image scan fails a root image.
uid=$(docker run --rm --entrypoint id "$image" -u)
if [ "$uid" = 0 ]; then
  echo "FAIL  the image runs as root"
  exit 1
fi
if [[ ! "$uid" =~ ^[0-9]+$ ]]; then
  echo "FAIL  could not read the image's user: id -u printed '$uid'"
  exit 1
fi
echo "PASS  the image runs as a non-root user (uid $uid)"

if $build_only; then
  echo "image=$image"
  exit 0
fi

# ${a[@]+"${a[@]}"}: an empty array under set -u, also in bash 3.2 (macOS)
docker run -d --name "$container" ${env_args[@]+"${env_args[@]}"} -p 127.0.0.1::8080 "$image" >/dev/null
port=$(docker port "$container" 8080/tcp | head -1 | sed 's/.*://')
status=000
for _ in $(seq 1 30); do
  status=$(curl -s -o /dev/null -w '%{http_code}' "http://127.0.0.1:$port/health" || true)
  [ "$status" = 200 ] && break
  sleep 1
done

if [ "$status" = 200 ]; then
  echo "PASS  the container answers /health with 200 on port 8080"
else
  echo "FAIL  /health answered $status"
  docker logs "$container" 2>&1 | tail -20
  exit 1
fi
