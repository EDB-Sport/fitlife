#!/usr/bin/env bash
# Restores an archive from tools/ops/mongodb-backup.sh into the compose stack's MongoDB (#1150), with mongorestore
# --drop inside the running `mongodb` container: each collection in the archive replaces the one in the database.
# The admin and config databases are left out: the service users come from deploy/compose/mongodb/init on a fresh
# volume, so a restore never changes who may log in. The root password is read inside the container and handed over in a temporary config file, as in the backup.
# Usage: tools/ops/mongodb-restore.sh --yes <archive>   (run from the repo root, with the stack up)
#        Without --yes it refuses and changes nothing: a restore overwrites what is in the databases now.
set -euo pipefail

ops=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
if [ "${1:-}" != --yes ] || [ -z "${2:-}" ]; then
  echo "mongodb-restore: a restore replaces the data in the stack's MongoDB. Run it as: $0 --yes <archive>" >&2
  exit 2
fi
archive=$2
if [ ! -f "$archive" ]; then
  echo "mongodb-restore: no archive at $archive." >&2
  exit 1
fi

if ! "$ops/mongodb-as-root.sh" mongorestore --quiet --nsExclude 'admin.*' --nsExclude 'config.*' --drop --archive --gzip < "$archive"; then
  echo "mongodb-restore: mongorestore failed." >&2
  exit 1
fi
echo "mongodb-restore: restored $archive."
