#!/usr/bin/env bash
# Checks that every Dockerfile builds on the SDK global.json pins (#1018): each `FROM mcr.microsoft.com/dotnet/sdk:<tag>`
# names global.json's sdk.version, alone or before a `-` (10.0.203 or 10.0.203-alpine3.23). The pin is exact with
# rollForward disable (#47), so a PR that moves it changes global.json and every Dockerfile together, or this fails.
# Dockerfiles: every file named Dockerfile or *.Dockerfile under the repo, outside .git, bin, obj and node_modules.
# Usage: tools/ci/check-sdk-pin.sh [repo root]   (default: this repo)
#   exit 0 = every SDK tag matches, 1 = one FAIL line per tag that doesn't, 2 = no sdk.version in global.json
# Runs on every PR through its test's last case (tools/ci/check-sdk-pin.test.sh), in scripts-and-rules.
set -uo pipefail

root=${1:-$(cd "$(dirname "$0")/../.." && pwd)}
pinned=
if [ -f "$root/global.json" ]; then
  pinned=$(sed -n -E 's/.*"version"[[:space:]]*:[[:space:]]*"([^"]+)".*/\1/p' "$root/global.json" | head -n 1)
fi
if [ -z "$pinned" ]; then
  echo "FAIL  $root/global.json has no sdk.version, so there is no pin to compare the Dockerfiles with" >&2
  exit 2
fi

sdk_from='^[[:space:]]*[Ff][Rr][Oo][Mm][[:space:]].*mcr\.microsoft\.com/dotnet/sdk:'
status=0
checked=0
while IFS= read -r file; do
  while IFS=: read -r line text; do
    tag=$(sed -E 's#.*mcr\.microsoft\.com/dotnet/sdk:([^[:space:]]+).*#\1#' <<<"$text" | tr -d '\r')
    checked=$((checked + 1))
    case $tag in
      "$pinned" | "$pinned"-*) ;;
      *)
        echo "FAIL  ${file#"$root"/}:$line builds on dotnet/sdk:$tag, but global.json pins $pinned. Move the pin in both (#47, #1018)"
        status=1
        ;;
    esac
  done < <(grep -n -E "$sdk_from" "$file")
done < <(find "$root" \( -name .git -o -name bin -o -name obj -o -name node_modules \) -prune -o \
  -type f \( -name Dockerfile -o -name '*.Dockerfile' \) -print | sort)

[ "$status" -eq 0 ] && echo "PASS  $checked dotnet/sdk tag(s) name global.json's SDK $pinned"
exit "$status"
