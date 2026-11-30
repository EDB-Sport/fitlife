#!/usr/bin/env bash
# milestone-collections: runs a milestone's end-to-end Postman collections against the deployed group (issue #694).
# .github/workflows/deploy.yml runs it after the smoke test when a milestone acceptance run asks for it.
# Tested by milestone-collections.test.sh. Run it from the repo root.
#
# COLLECTIONS     "all", or names in tests/postman/e2e without .postman_collection.json, separated by spaces or commas
# PUBLIC_URL      the deployed group's URL
# DEMO_MEDLEM_PASSWORD, DEMO_TRAENER_PASSWORD, DEMO_ADMIN_PASSWORD  the demo accounts' passwords
#
# Every collection runs, also after one failed. The run's summary page ($GITHUB_STEP_SUMMARY) lists each one and its
# result. Exit 1 if one failed, a named one doesn't exist, or there is none: a green run is the milestone's evidence.
# The JUnit reports go to newman/e2e-<name>.xml.
set -euo pipefail
shopt -s nullglob

folder=tests/postman/e2e
suffix=.postman_collection.json
: "${COLLECTIONS:?}" "${PUBLIC_URL:?}"
summary=${GITHUB_STEP_SUMMARY:-/dev/null}

if [ "$COLLECTIONS" = all ]; then
  names=""
  for collection in "$folder"/*"$suffix"; do
    name=${collection##*/}
    names="$names ${name%"$suffix"}"
  done
else
  names=${COLLECTIONS//,/ }
fi

{
  echo "## Milestone collections"
  echo
  echo "Commit \`$(git rev-parse HEAD)\`, against $PUBLIC_URL"
  echo
} >>"$summary"

if [ -z "${names// /}" ]; then
  echo "No collection in $folder, so nothing was checked." >>"$summary"
  echo "::error::there is no collection in $folder, so nothing was checked"
  exit 1
fi

# The passwords go in a globals file: on the command line they would show in the runner's process list.
umask 077
globals=$(mktemp "${RUNNER_TEMP:-${TMPDIR:-/tmp}}/e2e-globals.XXXXXX")
trap 'rm -f "$globals"' EXIT
jq -n '{values: [
  {key: "medlemPassword", value: env.DEMO_MEDLEM_PASSWORD, type: "secret", enabled: true},
  {key: "traenerPassword", value: env.DEMO_TRAENER_PASSWORD, type: "secret", enabled: true},
  {key: "adminPassword", value: env.DEMO_ADMIN_PASSWORD, type: "secret", enabled: true}
]}' >"$globals"

printf '| Collection | Result |\n|---|---|\n' >>"$summary"
failed=0

report() { # report <name> <result>
  echo "| $1 | $2 |" >>"$summary"
  if [ "$2" != passed ]; then
    echo "::error::milestone collection $1: $2"
    failed=1
  fi
}

set -f # a name is never a file pattern
for name in $names; do
  collection="$folder/$name$suffix"
  if [[ ! $name =~ ^[A-Za-z0-9_-]+$ ]] || [ ! -f "$collection" ]; then
    report "$name" "not found"
  elif npx --yes newman@6.2.3 run "$collection" \
    --environment tests/postman/environments/azure.postman_environment.json \
    --globals "$globals" \
    --env-var "baseUrl=$PUBLIC_URL" \
    --reporters cli,junit \
    --reporter-junit-export "newman/e2e-$name.xml"; then
    report "$name" passed
  else
    report "$name" failed
  fi
done

exit "$failed"
