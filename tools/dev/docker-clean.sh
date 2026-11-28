#!/usr/bin/env bash
# Removes the Testcontainers containers a killed or timed-out `dotnet test` left behind (#671): every container with
# the label org.testcontainers.session-id that was created more than N minutes ago, whatever its state, and never a
# younger one. A running session's containers are younger than the limit, so a running test is left alone.
# Usage: tools/dev/docker-clean.sh [minutes]   (default 30; on WSL: DOCKER=docker.exe tools/dev/docker-clean.sh)
#   exit 0  removed what was old, or nothing was old; 1  docker failed; 2  bad argument
# DOCKER names the docker command (default docker), as in preview.sh. Tests: tools/dev/docker-clean.test.sh
set -uo pipefail

docker_cmd=${DOCKER:-docker}
minutes=${1:-30}
if ! [[ $minutes =~ ^[0-9]+$ ]]; then
  echo "usage: tools/dev/docker-clean.sh [minutes]" >&2
  exit 2
fi
limit=$((10#$minutes * 60))

# One line per labelled container, in any state: "<name>|<image>|<createdAt>".
list=$("$docker_cmd" ps -a --filter label=org.testcontainers.session-id \
  --format '{{.Names}}|{{.Image}}|{{.CreatedAt}}') || {
  echo "error: could not list the Testcontainers containers" >&2
  exit 1
}

now=$(date +%s)
removed=0
while IFS='|' read -r name image created; do
  [ -n "$name" ] || continue
  created_epoch=$(date -d "${created% *}" +%s 2>/dev/null) || {
    echo "warning: cannot read the age of $name ($created); keeping it" >&2
    continue
  }
  age=$((now - created_epoch))
  [ "$age" -gt "$limit" ] || continue
  "$docker_cmd" rm -f "$name" >/dev/null || {
    echo "error: could not remove $name" >&2
    exit 1
  }
  echo "removed $name $image $((age / 60))m old"
  removed=$((removed + 1))
done <<<"$list"

if [ "$removed" -eq 0 ]; then
  echo "nothing to remove"
fi
