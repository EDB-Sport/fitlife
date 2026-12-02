#!/usr/bin/env bash
# Backs up every database of the compose stack's MongoDB into one gzip archive (#1150), with mongodump inside the
# running `mongodb` container. Taken by hand; Azure has no backup on purpose (#650, docs/TECHNICAL_REFERENCE.md).
# The root password is read inside the container from its own environment (MONGO_INITDB_ROOT_*) and handed to
# mongodump in a temporary config file (tools/ops/mongodb-as-root.sh), so it is never an argument and never in the log.
# Usage: tools/ops/mongodb-backup.sh [archive]   (run from the repo root, with the stack up)
#        Without an archive path it writes backups/mongodb-<UTC time>.archive.gz, which git ignores.
# Restore it with tools/ops/mongodb-restore.sh --yes <archive>.
set -euo pipefail

ops=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
archive=${1:-backups/mongodb-$(date -u +%Y%m%d-%H%M%S).archive.gz}
mkdir -p "$(dirname "$archive")"
archive=$(cd "$(dirname "$archive")" && pwd)/$(basename "$archive")

# Written to a temporary file first, so a failed dump leaves no half archive under the real name
partial="$archive.partial"
trap 'rm -f "$partial"' EXIT
if ! "$ops/mongodb-as-root.sh" mongodump --quiet --archive --gzip > "$partial"; then
  echo "mongodb-backup: mongodump failed; no archive written." >&2
  exit 1
fi
mv "$partial" "$archive"
echo "mongodb-backup: wrote $archive ($(wc -c < "$archive" | tr -d ' ') bytes)."
