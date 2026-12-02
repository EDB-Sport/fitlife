#!/usr/bin/env bash
# Tests for tools/ci/events-breaking.sh (issue #702), in throwaway git repos whose event schema is tagged v1.0.0:
# a required property that is gone or made optional, a retyped property (type, format, or the items of a list) and a
# new required property fail; a new optional property, a removed optional property, a new schema file, and a repo with
# no vX.Y.Z tag yet pass. The newest vX.Y.Z tag is the baseline (a service tag is not), only the schemas named are
# compared, and the JSON may have any layout (the real schemas in contracts/events/ are read too).
# Needs only git. Usage: tools/ci/events-breaking.test.sh
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
script="$here/events-breaking.sh"
real_schemas="$here/../../contracts/events"
repo=$(mktemp -d)
real=$(mktemp -d)
trap 'rm -rf "$repo" "$real"' EXIT
failures=0
where=$repo # the throwaway repo the next cases run in
args=()     # the schemas to name on the command line (none = every schema)

str='{"type":"string","minLength":1}'
when='{"type":"string","format":"date-time"}'
int='{"type":"integer"}'
ids='{"type":"array","items":{"type":"string","minLength":1}}'
# Quotes, braces, brackets, a colon, a backslash and a "required" list inside a string: none of it is structure
tricky='A \"demo\" event, {a: [b]}, a \\ backslash and \"required\": [\"zzz\"].'

# props <name> <schema JSON> ...: a "properties" object
props() {
  local out="" sep=""
  while [ "$#" -gt 0 ]; do
    out="$out$sep\"$1\":$2"
    sep=","
    shift 2
  done
  printf '{%s}' "$out"
}
# names <name> ...: a "required" array
names() {
  local out="" sep="" name
  for name in "$@"; do
    out="$out$sep\"$name\""
    sep=","
  done
  printf '[%s]' "$out"
}
# schema <file> <properties JSON> <required JSON> [<description>]: contracts/events/<file>.schema.json, minified
schema() {
  printf '{"$schema":"https://json-schema.org/draft/2020-12/schema","title":"Demo","description":"%s","type":"object","properties":%s,"required":%s,"additionalProperties":false}\n' \
    "${4:-$tricky}" "$2" "$3" > "$where/contracts/events/$1.schema.json"
}
# demo <properties JSON> <required JSON>: the schema the cases change
demo() { schema demo "$1" "$2"; }
commit() { git -C "$where" add -A && git -C "$where" commit -qm "$1"; }
new_repo() {
  git -C "$1" init -q
  git -C "$1" config user.email test@example.invalid
  git -C "$1" config user.name test
  mkdir -p "$1/contracts/events"
}

# expect_breaking <0|1> <description> [grep pattern the output has] [grep pattern it does not have]
expect_breaking() {
  local out status
  out=$(cd "$where" && "$script" ${args[@]+"${args[@]}"} 2>&1)
  status=$?
  if [ "$status" -eq "$1" ] && { [ -z "${3:-}" ] || grep -q "$3" <<<"$out"; } && { [ -z "${4:-}" ] || ! grep -q "$4" <<<"$out"; }; then
    pass "$2"
  else
    fail "$2 (exit $status, expected $1)"
    echo "$out" | tail -10
  fi
}

new_repo "$repo"
demo "$(props id "$str" startTime "$when" count "$int" memberIds "$ids" note "$str")" "$(names id startTime count memberIds)"
schema other "$(props id "$str")" "$(names id)"
commit "events"

expect_breaking 0 "no vX.Y.Z tag yet skips every schema" "no vX.Y.Z release tag yet"
git -C "$repo" tag v1.0.0

expect_breaking 0 "an unchanged schema passes" "demo.schema.json: comparing with v1.0.0"

demo "$(props id "$str" startTime "$when" memberIds "$ids" note "$str")" "$(names id startTime memberIds)"
expect_breaking 1 "a removed required property fails" '"count" is no longer required'

demo "$(props id "$str" startTime "$when" count "$int" memberIds "$ids" note "$str")" "$(names id startTime memberIds)"
expect_breaking 1 "a required property made optional fails" '"count" is no longer required'

demo "$(props id "$str" startTime "$when" count '{"type":"string"}' memberIds "$ids" note "$str")" "$(names id startTime count memberIds)"
expect_breaking 1 "a retyped property fails" 'property "count" no longer has type "integer"'

demo "$(props id "$str" startTime '{"type":"string","format":"date"}' count "$int" memberIds "$ids" note "$str")" "$(names id startTime count memberIds)"
expect_breaking 1 "a changed format fails" 'property "startTime" no longer has format "date-time"'

demo "$(props id "$str" startTime "$when" count "$int" memberIds '{"type":"array","items":{"type":"integer"}}' note "$str")" "$(names id startTime count memberIds)"
expect_breaking 1 "a retyped list item fails" 'property "memberIds" no longer has items/type "string"'

demo "$(props id "$str" startTime "$when" count "$int" memberIds "$ids" note "$str" reservationId "$str")" "$(names id startTime count memberIds reservationId)"
expect_breaking 1 "a new required property fails" '"reservationId" is now required'

demo "$(props id "$str" startTime "$when" count "$int" memberIds "$ids" note "$str")" "$(names id startTime count memberIds note)"
expect_breaking 1 "an optional property made required fails" '"note" is now required'

demo "$(props id "$str" startTime "$when" count "$int" memberIds "$ids" note "$str" extra "$str")" "$(names id startTime count memberIds)"
expect_breaking 0 "a new optional property passes"

demo "$(props id "$str" startTime "$when" count "$int" memberIds "$ids")" "$(names id startTime count memberIds)"
expect_breaking 0 "a removed optional property passes"

schema demo "$(props id "$str" startTime "$when" count "$int" memberIds "$ids" note "$str")" "$(names id startTime count memberIds)" "Another description, so the text alone changes."
expect_breaking 0 "a changed description passes"

# The same schema in another layout: 4-space indent, Windows line endings, properties and required in another order
printf '%s\r\n' \
  '{' \
  '    "title": "Demo",' \
  '    "required": ["memberIds", "count", "startTime", "id"],' \
  '    "properties": {' \
  '        "note": { "minLength": 1, "type": "string" },' \
  '        "memberIds": { "items": { "type": "string", "minLength": 1 }, "type": "array" },' \
  '        "count": { "type": "integer" },' \
  '        "startTime": { "format": "date-time", "type": "string" },' \
  '        "id": { "type": "string", "minLength": 1 }' \
  '    },' \
  '    "additionalProperties": false' \
  '}' > "$repo/contracts/events/demo.schema.json"
expect_breaking 0 "the same schema in another layout and order passes"

demo "$(props id "$str" startTime "$when" memberIds "$ids" note "$str")" "$(names id startTime memberIds)"
schema fresh "$(props id "$str")" "$(names id)"
args=(contracts/events/other.schema.json)
expect_breaking 0 "only the schemas named are compared" "other.schema.json: comparing" "demo.schema.json"
args=(contracts/events/demo.schema.json)
expect_breaking 1 "a named schema that breaks fails"
args=(contracts/events/missing.schema.json)
expect_breaking 1 "a named schema that doesn't exist fails" "does not exist"
args=()
expect_breaking 1 "with no schema named, every schema is compared" "other.schema.json: comparing"

rm "$repo/contracts/events/demo.schema.json"
expect_breaking 0 "a schema that is not at the tag yet is skipped" "fresh.schema.json: not at v1.0.0, a new schema, skipped"

printf 'not json\n' > "$repo/contracts/events/demo.schema.json"
expect_breaking 1 "a file that is not JSON fails without claiming a break" "not compared" "breaks its contract"

# A service tag is not the baseline: this change is not at v1.0.0 but is at zservice/v2.0.0 (a name that sorts
# after v, so a glob of every tag would put it first)
demo "$(props id "$str" startTime "$when" memberIds "$ids" note "$str")" "$(names id startTime memberIds)"
rm "$repo/contracts/events/fresh.schema.json"
commit "remove count"
git -C "$repo" tag zservice/v2.0.0
expect_breaking 1 "a service tag is not the baseline" "comparing with v1.0.0"

# The newest tag is the baseline, by version and not by name: v1.10.0 is newer than v1.9.0
git -C "$repo" tag v1.10.0
git -C "$repo" tag v1.9.0 v1.0.0
expect_breaking 0 "the newest vX.Y.Z tag is the baseline" "comparing with v1.10.0"

# The real schemas in contracts/events/: read without a false finding, and a real break is found
where=$real
new_repo "$real"
cp "$real_schemas"/*.schema.json "$real/contracts/events/"
commit "events"
git -C "$real" tag v1.0.0
expect_breaking 0 "the schemas in contracts/events/ are the same as themselves" "reservation-made.schema.json: comparing with v1.0.0"
# the first name in the "required" list of a real schema goes
awk 'drop { drop = 0; next } { print } /^  "required": \[/ { drop = 1 }' "$real_schemas/reservation-cancelled.schema.json" > "$real/contracts/events/reservation-cancelled.schema.json"
expect_breaking 1 "a required property removed from a real schema fails" "is no longer required"

rm "$real"/contracts/events/*.schema.json
expect_breaking 0 "a tag and no schema in the working tree passes (an empty list, bash 3.2, #87)"

exit "$failures"
