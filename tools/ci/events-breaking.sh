#!/usr/bin/env bash
# Fails when an event schema breaks its contract at the last release (issue #702, docs/TECHNICAL_REFERENCE.md section 8).
# Compares each contracts/events/*.schema.json in the working tree with the same file at the newest vX.Y.Z tag: the tag
# of the release as a whole (METHODOLOGY section 2.1). An event belongs to no one service's folder and its publisher is
# written only in prose, so a <service>/vX.Y.Z tag is not a baseline. No vX.Y.Z tag yet (before the first release), or a
# schema that is not at the tag (a new event), is skipped.
# Breaking: a name that is no longer in "required" (removed, or made optional), a name that is now in "required" (new,
# or made required), and a property that no longer has a "type" or "format" it had (also the "items" of a list).
# Not breaking: a new schema file, a new optional property, a removed optional property, a changed description.
# Usage: tools/ci/events-breaking.sh [<schema> ...]   (from the repo root; no arguments = every contracts/events/*.schema.json)
# Exit code 0 = no breaking change, 1 = at least one (or a schema could not be read: only a break says "breaks its contract").
# Needs only git, and the awk and sort every shell has: the JSON is read by the awk program below, so no jq and no image.
# The release gate (#94, tools/ci/release-gate.sh) runs it next to oasdiff-breaking.sh.
set -uo pipefail

# compare <base> <revision>: one line per breaking change, sorted; exit 2 when a file is not JSON.
# The awk program reads the base, then the revision. It keeps only what the rules above look at, by path (the keys down
# to a value, joined with /; a list adds [] and no index, so its entries are a set):
#   required/[]            each name in the top-level "required" list
#   properties/<name>      each property name
#   properties/<name>/...  each "type" and "format" of a property, also of its "items"
compare() {
  LC_ALL=C awk '
    function die(why) {
      print why > "/dev/stderr"
      failed = 1
      exit 2
    }
    # scalar(value): a string, number, true, false or null at the current path
    function scalar(value,   path, i, name, rest, slash) {
      for (i = 1; i <= depth; i++) path = path (i > 1 ? "/" : "") key[i]
      if (path == "required/[]") {
        required[side, value] = 1
      } else if (index(path, "properties/") == 1) {
        rest = substr(path, 12)
        slash = index(rest, "/")
        if (slash == 0) return
        name = substr(rest, 1, slash - 1)
        rest = substr(rest, slash + 1)
        if (rest ~ /(^|\/)(type|format)(\/\[\])?$/) typed[side, name, rest, value] = 1
      }
    }
    # string(text): an object key before its colon, otherwise a value
    function string(text) {
      if (kind[depth] == "{" && !inval[depth]) {
        key[depth] = substr(text, 2, length(text) - 2)
        if (depth == 2 && key[1] == "properties") property[side, key[depth]] = 1
      } else {
        scalar(text)
      }
    }
    FNR == 1 {
      if (depth != 0) die(file ": the JSON ends inside an object or a list")
      file = FILENAME
      depth = 0
    }
    {
      side = (FILENAME == ARGV[1]) ? "base" : "revision"
      line = $0
      while (line != "") {
        c = substr(line, 1, 1)
        n = 1
        if (c == " " || c == "\t" || c == "\r") {
          # white space
        } else if (c == "{" || c == "[") {
          depth++
          kind[depth] = c
          key[depth] = (c == "[") ? "[]" : ""
          inval[depth] = 0
        } else if (c == "}" || c == "]") {
          if (depth < 1) die(FILENAME ": an unmatched " c)
          depth--
        } else if (c == ",") {
          inval[depth] = 0
        } else if (c == ":") {
          inval[depth] = 1
        } else if (match(line, /^"([^"\\]|\\.)*"/)) {
          n = RLENGTH
          string(substr(line, 1, n))
        } else if (match(line, /^(-?[0-9][-+.0-9eE]*|true|false|null)/)) {
          n = RLENGTH
          scalar(substr(line, 1, n))
        } else {
          die(FILENAME ": not JSON near: " substr(line, 1, 20))
        }
        line = substr(line, n + 1)
      }
    }
    END {
      if (failed) exit 2
      if (depth != 0) die(FILENAME ": the JSON ends inside an object or a list")
      for (k in required) {
        split(k, f, SUBSEP)
        if (f[1] == "base" && !(("revision", f[2]) in required)) print f[2] " is no longer required"
        if (f[1] == "revision" && !(("base", f[2]) in required)) print f[2] " is now required"
      }
      for (k in typed) {
        split(k, f, SUBSEP)
        if (f[1] == "base" && (("revision", f[2]) in property) && !(("revision", f[2], f[3], f[4]) in typed)) {
          print "property \"" f[2] "\" no longer has " f[3] " " f[4]
        }
      }
    }
  ' "$1" "$2" | sort
}

if [ "$#" -gt 0 ]; then
  schemas=("$@")
else
  schemas=()
  for file in contracts/events/*.schema.json; do
    [ -e "$file" ] && schemas+=("$file")
  done
fi

tag=$(git tag --list 'v[0-9]*' --sort=-v:refname | head -1)
if [ -z "$tag" ]; then
  echo "events: no vX.Y.Z release tag yet, skipped"
  exit 0
fi

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
broken=0

for schema in ${schemas[@]+"${schemas[@]}"}; do # guarded: an empty array is unbound under set -u in bash 3.2 (#87)
  if [ ! -f "$schema" ]; then
    echo "::error title=Event schema not compared::$schema does not exist."
    broken=1
    continue
  fi
  if ! git show "$tag:$schema" > "$work/base.json" 2>/dev/null; then
    echo "$schema: not at $tag, a new schema, skipped"
    continue
  fi

  echo "$schema: comparing with $tag"
  findings=$(compare "$work/base.json" "$schema")
  status=$?
  if [ "$status" -ne 0 ]; then
    echo "::error title=Event schema not compared::$schema or its copy at $tag is not JSON, so it was not compared."
    broken=1
  elif [ -n "$findings" ]; then
    sed 's/^/  /' <<<"$findings"
    echo "::error title=Breaking event change::$schema breaks its contract at $tag. Keep the old schema valid: add the change as an optional property, or as a new event next to this one."
    broken=1
  fi
done

exit "$broken"
