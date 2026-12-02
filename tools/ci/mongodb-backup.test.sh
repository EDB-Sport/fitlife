#!/usr/bin/env bash
# Tests for tools/ops/mongodb-backup.sh, tools/ops/mongodb-restore.sh and tools/ops/mongodb-as-root.sh (#1150). A stub `docker` logs its arguments
# and what it gets on stdin, so no Docker is needed. Here because CI runs every tools/ci/*.test.sh.
# Usage: tools/ci/mongodb-backup.test.sh   (exit code 0 = every case passes)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

here=$(cd "$(dirname "$0")" && pwd)
backup="$here/../ops/mongodb-backup.sh"
restore="$here/../ops/mongodb-restore.sh"
as_root="$here/../ops/mongodb-as-root.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
failures=0

# The stub docker: one line per call in $CALLS. `exec ... mongodump` prints a made-up archive; `exec ... mongorestore`
# saves what it reads on stdin in $CALLS.restored. STUB_DOCKER_FAILS=1 makes every call fail.
mkdir -p "$work/bin"
cat > "$work/bin/docker" <<'EOF'
#!/usr/bin/env bash
echo "docker $* (in ${PWD##*/})" >> "$CALLS"
[ "${STUB_DOCKER_FAILS:-0}" = 1 ] && exit 1
if [[ " $* " == *mongodump* ]]; then printf 'made-up archive'; fi
if [[ " $* " == *mongorestore* ]]; then cat > "$CALLS.restored"; fi
exit 0
EOF
chmod +x "$work/bin/docker"

# fixture: a repo with deploy/compose. Prints its path.
fixture() {
  local repo
  repo=$(mktemp -d "$work/repo.XXXXXX")
  mkdir -p "$repo/deploy/compose"
  echo "$repo"
}

# run <repo> <script> <arguments...>: sets $status, $out and $calls
run() {
  local repo=$1 script=$2
  shift 2
  : > "$work/calls"
  rm -f "$work/calls.restored"
  out=$(cd "$repo" && PATH="$work/bin:$PATH" CALLS="$work/calls" "$script" "$@" 2>&1)
  status=$?
  calls=$(cat "$work/calls")
}

# 1. The backup: one gzip archive from mongodump in the compose mongodb container, to the path given
repo=$(fixture)
run "$repo" "$backup" "$repo/backup.archive.gz"
expect "the backup passes" test "$status" -eq 0
expect "it runs mongodump in the compose mongodb container, from deploy/compose" grep -qE '^docker compose exec -T mongodb .*mongodump .*--archive --gzip.* \(in compose\)$' <<<"$calls"
expect "the archive is what mongodump wrote" test "$(cat "$repo/backup.archive.gz" 2>/dev/null)" = "made-up archive"
expect "it names the archive it wrote" grep -qF "$repo/backup.archive.gz" <<<"$out"
expect "the password comes from the container's environment" grep -qF '$MONGO_INITDB_ROOT_PASSWORD' <<<"$calls"
expect "mongodump gets no --password argument" bash -c '! grep -qF -- --password <<<"$1"' _ "$calls"
expect "mongodump reads the password from a config file" grep -qE -- '--config "\$config"' <<<"$calls"
expect "the config file is made private and deleted when mongodump exits" grep -qE "umask 077.*trap 'rm -f \"\\\$config\"' EXIT" <<<"$calls"

# 2. Without a path, the archive goes to backups/, which git ignores
repo=$(fixture)
run "$repo" "$backup"
written=$(ls "$repo"/backups/mongodb-*.archive.gz 2>/dev/null | head -1)
expect "without a path it writes backups/mongodb-<time>.archive.gz" test -n "$written"
expect "backups/ is in .gitignore" grep -qxF 'backups/' "$here/../../.gitignore"
expect "an archive anywhere in the repo is ignored" git -C "$here/../.." check-ignore -q docs/mongodb.archive.gz

# 3. A failed mongodump fails the backup and leaves no half archive
repo=$(fixture)
STUB_DOCKER_FAILS=1 run "$repo" "$backup" "$repo/backup.archive.gz"
expect "a failed mongodump fails the backup" test "$status" -ne 0
expect "a failed backup leaves no archive" test ! -e "$repo/backup.archive.gz"

# 4. The restore refuses without --yes, and touches nothing
repo=$(fixture)
echo 'made-up archive' > "$repo/backup.archive.gz"
run "$repo" "$restore" "$repo/backup.archive.gz"
expect "the restore refuses without --yes" test "$status" -ne 0
expect "without --yes it calls no docker" test -z "$calls"
expect "it says --yes is needed" grep -qF -- '--yes' <<<"$out"

# 5. With --yes it feeds the archive to mongorestore --drop, and leaves the users to mongodb/init
run "$repo" "$restore" --yes "$repo/backup.archive.gz"
expect "the restore with --yes passes" test "$status" -eq 0
expect "it runs mongorestore --drop with the gzip archive in the compose mongodb container" grep -qE '^docker compose exec -T mongodb .*mongorestore .*--drop.*--archive --gzip.* \(in compose\)$' <<<"$calls"
expect "mongorestore gets the archive on stdin" test "$(cat "$work/calls.restored" 2>/dev/null)" = "made-up archive"
expect "it restores neither admin nor config, whose users mongodb/init makes" grep -qF -- "--nsExclude admin.* --nsExclude config.*" <<<"$calls"
expect "mongorestore gets no --password argument" bash -c '! grep -qF -- --password <<<"$1"' _ "$calls"

# 6. A missing archive fails before Docker is called
run "$repo" "$restore" --yes "$repo/missing.archive.gz"
expect "a missing archive fails the restore" test "$status" -ne 0
expect "a missing archive calls no docker" test -z "$calls"

# 7. mongodb-as-root.sh runs only mongodump and mongorestore
repo=$(fixture)
run "$repo" "$as_root" mongosh --eval 'db.dropDatabase()'
expect "the root helper refuses another tool" test "$status" -eq 2
expect "a refused tool calls no docker" test -z "$calls"

exit "$failures"
