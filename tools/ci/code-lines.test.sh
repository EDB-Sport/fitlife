#!/usr/bin/env bash
# Tests for tools/ci/code-lines.sh (#665): the two helpers tdd-check.sh and mutation.sh share.
# code_lines reads a C# file on stdin and prints the lines that hold code; has_multiline_string <commit> <file>
# says whether the file uses a multi-line string (""", @" or @$"; $@" holds @", so the @" pattern matches it).
# The awk string state is reset on every line (#484), so the raw-string case below pins today's wrong output
# on purpose, labelled known wrong, instead of hiding it.
# Usage: tools/ci/code-lines.test.sh   (exit 0 = every case passes)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

here=$(cd "$(dirname "$0")" && pwd)
. "$here/code-lines.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
failures=0

# show_lines <label> <text>: an indented block under a FAIL line
show_lines() {
  echo "      $1:"
  if [ -n "$2" ]; then printf '%s\n' "$2" | sed 's/^/        /'; else echo '        (no lines)'; fi
}

# expect_lines <case> <expected output> : the C# input is on stdin
expect_lines() {
  local name=$1 want=$2 got
  got=$(code_lines)
  if [ "$got" = "$want" ]; then
    echo "PASS  $name"
  else
    echo "FAIL  $name"
    show_lines want "$want"
    show_lines got "$got"
    failures=$((failures + 1))
  fi
}

# code_lines
expect_lines 'a block comment across several lines is dropped' 'int x = 1;' <<'CS'
/*
 * a block
 * comment
 */
int x = 1;
CS

expect_lines 'a // inside a string is not a comment' 'var url = "http://example.com";' <<'CS'
var url = "http://example.com";
CS

expect_lines 'a /* inside a string does not start a block comment' 'var open = "/*";
int x = 1;' <<'CS'
var open = "/*";
int x = 1;
CS

expect_lines 'a line with code before a trailing comment is kept' 'int x = 1; // trailing' <<'CS'
int x = 1; // trailing
CS

expect_lines 'an empty file gives no lines' '' </dev/null

# Known wrong today (#484): code_lines resets its string state on every line, so inside a raw string a line
# that starts with // is read as a comment and dropped. Pinning the wrong output keeps the bug visible; the
# day #484 is fixed, this case fails and its expectation changes to keep the line.
expect_lines 'known wrong (#484): a // line inside a raw string is dropped' 'var text = """
""";' <<'CS'
var text = """
// inside a raw string
""";
CS

# has_multiline_string: a git repo with one file per string form, and a plain one.
repo=$work/repo
git init -q "$repo"
git -C "$repo" config user.email test@example.invalid
git -C "$repo" config user.name code-lines-test
printf 'var text = """\nraw string\n""";\n' > "$repo/raw.cs"
printf 'var text = @"\nverbatim string\n";\n' > "$repo/verbatim.cs"
printf 'var text = @$"\nvalue {x}\n";\n' > "$repo/at-dollar.cs"
printf 'var text = $@"\nvalue {x}\n";\n' > "$repo/dollar-at.cs"
printf 'var n = 1;\n' > "$repo/plain.cs"
git -C "$repo" add -A
git -C "$repo" commit -q -m strings

# expect_multiline <case> <file> <true|false>: has_multiline_string at HEAD of the fixture repo
expect_multiline() {
  local name=$1 file=$2 want=$3 got
  if (cd "$repo" && has_multiline_string HEAD "$file"); then got=true; else got=false; fi
  if [ "$got" = "$want" ]; then
    echo "PASS  $name"
  else
    echo "FAIL  $name (want $want, got $got)"
    failures=$((failures + 1))
  fi
}

expect_multiline 'a raw string (""") counts' raw.cs true
expect_multiline 'a verbatim string (@") counts' verbatim.cs true
expect_multiline 'an interpolated verbatim string (@$") counts' at-dollar.cs true
# Verify first (#665): line 22 does not list $@", but $@" holds @", so the @" pattern matches it.
expect_multiline 'an interpolated verbatim string ($@") counts' dollar-at.cs true
expect_multiline 'a plain file does not count' plain.cs false

if [ "$failures" -gt 0 ]; then
  echo "$failures failure(s)"
  exit 1
fi
echo "all checks passed"
