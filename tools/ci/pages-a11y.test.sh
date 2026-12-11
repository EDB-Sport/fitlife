#!/usr/bin/env bash
# Tests for tools/ci/pages-a11y.sh (issue #1363): axe-core, run in jsdom, on the Pages site's HTML, plus a check of our
# own: one <main>, and a caption on every table (no axe rule asks for one). A page without exactly one <main>, or a table with no
# caption, fails and is named with the rule; a page with both passes. Needs node and npm (Node 22 or newer, as jsdom asks).
# Usage: tools/ci/pages-a11y.test.sh   (exit code 0 = every case passes)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

here=$(cd "$(dirname "$0")" && pwd)
script="$here/pages-a11y.sh"
failures=0
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT

# page <file> <body>: a page as the Pages scripts write them (lang, title, viewport), with the given body
page() {
  cat >"$1" <<HTML
<!DOCTYPE html>
<html lang="en">
<head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><title>FitLife reports</title></head>
<body>
$2
</body>
</html>
HTML
}
table='<table><caption>Deploys per week</caption><thead><tr><th scope="col">Week</th><th scope="col">Deploys</th></tr></thead><tbody><tr><td>2026-11-30</td><td>3</td></tr></tbody></table>'
run() { out=$("$script" "$@" 2>&1); status=$?; }
test_report_captured() { test_report_tail out "${out-}"; }

page "$tmp/good.html" "<main><h1>FitLife reports</h1>$table</main>"
run "$tmp/good.html"
expect "a page with a <main> and captioned tables passes" [ "$status" -eq 0 ]
expect "a passing page is named in the output" grep -qF "good.html" <<<"$out"

page "$tmp/no-main.html" "<div><h1>FitLife reports</h1>$table</div>"
run "$tmp/no-main.html"
expect "a page with no <main> fails" [ "$status" -eq 1 ]
expect "the failure names the one-main rule and the page" grep -q "no-main.html.*one-main" <<<"$out"
expect "axe's own rules run too: content outside a landmark is named" grep -q "no-main.html.*region" <<<"$out"

page "$tmp/no-caption.html" "<main><h1>FitLife reports</h1>${table/<caption>Deploys per week<\/caption>/}</main>"
run "$tmp/no-caption.html"
expect "a table with no caption fails" [ "$status" -eq 1 ]
expect "the failure names the caption rule and the page" grep -q "no-caption.html.*table-caption" <<<"$out"

run "$tmp/good.html" "$tmp/no-main.html"
expect "one failing page of two fails the run" [ "$status" -eq 1 ]

run "$tmp/missing.html"
expect "a page that doesn't exist fails" [ "$status" -ne 0 ]

run
expect "no page: exit code 2 with the usage" [ "$status" -eq 2 ]

exit "$failures"
