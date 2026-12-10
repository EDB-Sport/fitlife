#!/usr/bin/env bash
# Runs a PR's head locally, so a person can try a feature by hand (issue #521): fetches the head, makes a git worktree
# of it next to this checkout, starts the compose stack there with --build and --wait, and prints the demo log-ins.
# Usage: tools/dev/preview.sh <pr> [--full]   (on WSL: GH=gh.exe tools/dev/preview.sh <pr>)
#        tools/dev/preview.sh --down <pr>     stops that PR's stack and removes its worktree (#1010)
#   exit 0  the stack is up, or --down finished; 1  the PR isn't found or isn't open, or compose failed;
#          2  usage; 3  two preview stacks are already up, so this one was refused (#1010)
# The light stack by default (#1009): without loki, grafana and mock-server, which .env.example puts in the profile
# `full`. --full starts every container, for the monitoring, the payment stand-in or api-tests-style work.
# The worktree is <parent of this checkout>/fitlife-pr-<pr> (PREVIEW_DIR sets the parent). A second run moves it to the
# PR's newest head. Your own checkout is not touched: no checkout, switch or stash in it.
# The stack runs under its own compose project name, fitlife-pr-<pr>, so it doesn't replace your own stack's
# containers. Both use the ports in their .env, so stop your own stack first (or change the *_PORT values there).
# At most two preview stacks run at once (#1010): when two or more are up, the run is refused, and the message names
# them and prints the stop command for the oldest. --down runs `docker compose -p fitlife-pr-<pr> down -v` and then
# `git worktree remove --force` on that PR's worktree; a failed start runs the same down -v before it exits.
# A missing deploy/compose/.env in the worktree is created from .env.example (made-up passwords, as in CI).
# GH, GIT and DOCKER name the commands (default gh, git, docker). Tests: tools/dev/preview.test.sh
set -uo pipefail

repo=EDB-Sport/fitlife
gh_cmd=${GH:-gh}
git_cmd=${GIT:-git}
docker_cmd=${DOCKER:-docker}
usage() {
  echo "usage: tools/dev/preview.sh <pr number> [--full]" >&2
  echo "       tools/dev/preview.sh --down <pr number>" >&2
}
mode=up
full=0
case "${1-}" in
  --down)
    mode=down
    pr=${2-}
    if [ $# -ne 2 ]; then
      usage
      exit 2
    fi
    ;;
  *)
    pr=${1-}
    if [ $# -eq 2 ] && [ "$2" = "--full" ]; then
      full=1
    elif [ $# -ne 1 ]; then
      usage
      exit 2
    fi
    ;;
esac
if ! [[ $pr =~ ^[0-9]+$ ]]; then
  usage
  exit 2
fi

root=$("$git_cmd" rev-parse --show-toplevel) || exit 2
dir="${PREVIEW_DIR:-$(dirname "$root")}/fitlife-pr-$pr"
project="fitlife-pr-$pr"
compose_dir="$dir/deploy/compose"

if [ "$mode" = down ]; then
  if [ ! -d "$dir" ]; then
    echo "error: there is no worktree at $dir, so PR #$pr has no preview to stop"
    exit 1
  fi
  (cd "$compose_dir" && "$docker_cmd" compose -p "$project" down -v) || {
    echo "error: could not stop $project; the worktree is kept at $dir"
    exit 1
  }
  "$git_cmd" worktree remove --force "$dir" || {
    echo "error: $project is stopped, but its worktree $dir could not be removed"
    exit 1
  }
  echo "Stopped $project and removed the worktree $dir."
  exit 0
fi

pr_line=$("$gh_cmd" pr view "$pr" -R "$repo" --json state,headRefName,headRefOid \
  --jq '[.state, .headRefName, .headRefOid] | join(" ")' 2>/dev/null) || {
  echo "error: PR #$pr not found in $repo"
  exit 1
}
# gh on Windows may print CRLF (#527)
read -r state branch head <<<"$(tr -d '\r' <<<"$pr_line")"
if [ "$state" != OPEN ]; then
  echo "error: PR #$pr is $state, not open"
  exit 1
fi

# The guard (#1010): a third preview stack would compete for the same .env ports and leave a third worktree behind.
running=$("$docker_cmd" ps --filter label=com.docker.compose.project \
  --format '{{.Label "com.docker.compose.project"}}|{{.CreatedAt}}' 2>/dev/null) || {
  echo "warning: could not list the running preview stacks; starting anyway" >&2
  running=""
}
preview_stacks=$(printf '%s\n' "$running" | cut -d'|' -f1 | grep -E '^fitlife-pr-[0-9]+$' | sort -u)
stack_count=$(printf '%s\n' "$preview_stacks" | grep -c .)
if [ "$stack_count" -ge 2 ]; then
  oldest=$(printf '%s\n' "$running" | grep -E '^fitlife-pr-[0-9]+\|' | sort -t'|' -k2 | sed -n '1s/|.*//p')
  stack_names=$(printf '%s\n' "$preview_stacks" | tr '\n' ',' | sed 's/,$//')
  echo "error: $stack_count preview stacks are already up: $stack_names"
  echo "Stop the oldest first: tools/dev/preview.sh --down ${oldest#fitlife-pr-}"
  echo "  or: cd $(dirname "$dir")/$oldest/deploy/compose && docker compose -p $oldest down -v"
  exit 3
fi

"$git_cmd" fetch origin "pull/$pr/head" || {
  echo "error: could not fetch the head of PR #$pr"
  exit 1
}
if [ -d "$dir" ]; then
  "$git_cmd" -C "$dir" checkout --detach "$head" || exit 1
else
  "$git_cmd" worktree add --detach "$dir" "$head" || exit 1
fi
echo "PR #$pr ($branch, ${head:0:7}) is checked out in $dir"

if [ ! -f "$compose_dir/.env" ]; then
  cp "$compose_dir/.env.example" "$compose_dir/.env" || exit 1
  echo "Created $compose_dir/.env from .env.example (made-up passwords)."
fi
port=$(sed -n 's/^GATEWAY_PORT=\([0-9]*\).*/\1/p' "$compose_dir/.env" | tail -1)

if [ "$full" -eq 1 ]; then
  echo "Starting the full stack (project $project). A first start on a cold machine can take about 10 minutes (#320)."
  # --profile full and not the worktree's .env: an .env made before the profile (#1009) has no COMPOSE_PROFILES
  (cd "$compose_dir" && "$docker_cmd" compose --profile full -p "$project" up -d --build --wait) || {
    echo "error: docker compose failed; see its output above. Stopping what started: docker compose -p $project down -v"
    (cd "$compose_dir" && "$docker_cmd" compose --profile full -p "$project" down -v) \
      || echo "warning: the cleanup failed too; stop it by hand: cd $compose_dir && COMPOSE_PROFILES=full docker compose -p $project down -v" >&2
    exit 1
  }
else
  echo "Starting the light stack (project $project). A first start on a cold machine can take about 10 minutes (#320)."
  # The light set (#1009): an empty COMPOSE_PROFILES wins over the .env's COMPOSE_PROFILES=full
  (cd "$compose_dir" && env COMPOSE_PROFILES= "$docker_cmd" compose -p "$project" up -d --build --wait) || {
    echo "error: docker compose failed; see its output above. Stopping what started: docker compose -p $project down -v"
    (cd "$compose_dir" && "$docker_cmd" compose -p "$project" down -v) \
      || echo "warning: the cleanup failed too; stop it by hand: cd $compose_dir && docker compose -p $project down -v" >&2
    exit 1
  }
fi

cat <<EOF

PR #$pr runs at http://localhost:${port:-8080}
Demo log-ins: medlem@fitlife.example, traener@fitlife.example, admin@fitlife.example
Passwords: DEMO_MEDLEM_PASSWORD, DEMO_TRAENER_PASSWORD and DEMO_ADMIN_PASSWORD in $compose_dir/.env

Stop it:              tools/dev/preview.sh --down $pr
                      (docker compose -p $project down -v and git worktree remove --force $dir)
EOF
