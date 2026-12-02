#!/usr/bin/env bash
# Backs up every database of the compose stack's MongoDB into one gzip archive (#1150), with mongodump inside the
# running `mongodb` container. Taken by hand; Azure has no backup on purpose (#650, docs/TECHNICAL_REFERENCE.md).
# The root password is read inside the container from its own environment (MONGO_INITDB_ROOT_*), so it is never an
# argument on this machine and never in the log.
# Usage: tools/ops/mongodb-backup.sh [archive]   (run from the repo root, with the stack up)
#        Without an archive path it writes backups/mongodb-<UTC time>.archive.gz, which git ignores.
# Restore it with tools/ops/mongodb-restore.sh --yes <archive>.
set -euo pipefail

compose_dir=deploy/compose
archive=${1:-backups/mongodb-$(date -u +%Y%m%d-%H%M%S).archive.gz}
mkdir -p "$(dirname "$archive")"
archive=$(cd "$(dirname "$archive")" && pwd)/$(basename "$archive")

# Written to a temporary file first, so a failed dump leaves no half archive under the real name
partial="$archive.partial"
trap 'rm -f "$partial"' EXIT
# shellcheck disable=SC2016 # the variables are expanded inside the container, from its environment
if ! (cd "$compose_dir" && docker compose exec -T mongodb sh -c \
    'mongodump --quiet --username "$MONGO_INITDB_ROOT_USERNAME" --password "$MONGO_INITDB_ROOT_PASSWORD" --authenticationDatabase admin --archive --gzip') > "$partial"; then
  echo "mongodb-backup: mongodump failed; no archive written." >&2
  exit 1
fi
mv "$partial" "$archive"
echo "mongodb-backup: wrote $archive ($(wc -c < "$archive" | tr -d ' ') bytes)."
