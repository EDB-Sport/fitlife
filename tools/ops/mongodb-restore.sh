#!/usr/bin/env bash
# Restores an archive from tools/ops/mongodb-backup.sh into the compose stack's MongoDB (#1150), with mongorestore
# --drop inside the running `mongodb` container: each collection in the archive replaces the one in the database.
# The admin and config databases are left out: the service users come from deploy/compose/mongodb/init on a fresh
# volume, so a restore never changes who may log in. The root password is read inside the container, as in the backup.
# Usage: tools/ops/mongodb-restore.sh --yes <archive>   (run from the repo root, with the stack up)
#        Without --yes it refuses and changes nothing: a restore overwrites what is in the databases now.
set -euo pipefail

compose_dir=deploy/compose
if [ "${1:-}" != --yes ] || [ -z "${2:-}" ]; then
  echo "mongodb-restore: a restore replaces the data in the stack's MongoDB. Run it as: $0 --yes <archive>" >&2
  exit 2
fi
archive=$2
if [ ! -f "$archive" ]; then
  echo "mongodb-restore: no archive at $archive." >&2
  exit 1
fi

# shellcheck disable=SC2016 # the variables are expanded inside the container, from its environment
if ! (cd "$compose_dir" && docker compose exec -T mongodb sh -c \
    'mongorestore --quiet --username "$MONGO_INITDB_ROOT_USERNAME" --password "$MONGO_INITDB_ROOT_PASSWORD" --authenticationDatabase admin --nsExclude '"'admin.*' --nsExclude 'config.*'"' --drop --archive --gzip') < "$archive"; then
  echo "mongodb-restore: mongorestore failed." >&2
  exit 1
fi
echo "mongodb-restore: restored $archive."
