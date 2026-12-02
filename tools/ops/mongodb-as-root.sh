#!/usr/bin/env bash
# Runs mongodump or mongorestore as the root user inside the compose stack's running `mongodb` container (#1150), for
# tools/ops/mongodb-backup.sh and tools/ops/mongodb-restore.sh. Standard input and output pass through.
# The root password is never an argument, here or in the container, where `ps` could show it: the container's shell
# writes it from its own environment (MONGO_INITDB_ROOT_PASSWORD) into a temporary config file only root can read,
# the tool reads it with --config, and the file is deleted when the tool exits.
# Usage: tools/ops/mongodb-as-root.sh <mongodump|mongorestore> [options]   (run from the repo root, with the stack up)
set -euo pipefail

compose_dir=deploy/compose
case "${1:-}" in
  mongodump | mongorestore) ;;
  *) echo "mongodb-as-root: runs mongodump or mongorestore, not '${1:-}'." >&2; exit 2 ;;
esac

# Expanded by the container's shell, not here. printf is a shell builtin, so the password is in no process's arguments.
# The config file is YAML: the password goes in single quotes, with each ' doubled.
read -r -d '' as_root <<'SH' || true
umask 077
config=$(mktemp)
trap 'rm -f "$config"' EXIT
printf '%s' "$MONGO_INITDB_ROOT_PASSWORD" | sed "s/'/''/g; s/^/password: '/; s/\$/'/" > "$config"
"$@" --config "$config" --username "$MONGO_INITDB_ROOT_USERNAME" --authenticationDatabase admin
SH
as_root=${as_root//$'\n'/; } # one line, so a log of the docker call shows it whole

cd "$compose_dir"
docker compose exec -T mongodb sh -c "$as_root" sh "$@"
