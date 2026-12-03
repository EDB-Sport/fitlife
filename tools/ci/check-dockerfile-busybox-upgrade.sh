#!/usr/bin/env bash
# Checks that every service Dockerfile's runtime stage upgrades busybox (#1242): the pinned aspnet tag still ships
# busybox 1.37.0-r31, which Trivy fails on CVE-2026-140044 (HIGH, fixed in 1.37.0-r32), and an apk upgrade of
# libcrypto3 and libssl3 alone leaves it installed. The runtime stage is the last FROM, the image that ships; its
# `RUN apk upgrade --no-cache ...` line must name busybox. The build stage ships nothing, so its lines are not checked.
# Usage: tools/ci/check-dockerfile-busybox-upgrade.sh [Dockerfile...]   (default: src/*/Dockerfile)
#        REPO_ROOT=<dir> checks the Dockerfiles of another tree (the tests' fixture repo)
# Runs on every PR through its test's last case (tools/ci/check-dockerfile-busybox-upgrade.test.sh).
set -uo pipefail

root=${REPO_ROOT:-$(cd "$(dirname "$0")/../.." && pwd)}

shopt -s nullglob
if [ $# -eq 0 ]; then
  set -- "$root"/src/*/Dockerfile
fi
if [ $# -eq 0 ]; then
  echo "FAIL  no Dockerfiles found under src/*/"
  exit 1
fi

from_line='^[[:space:]]*[Ff][Rr][Oo][Mm][[:space:]]'
run_line='^[[:space:]]*[Rr][Uu][Nn][[:space:]]'
apk_upgrade='[Aa][Pp][Kk][[:space:]]+[Uu][Pp][Gg][Rr][Aa][Dd][Ee]([[:space:]]|$)'
busybox_word='(^|[^[:alnum:]_-])busybox([^[:alnum:]_-]|$)'
status=0

for file in "$@"; do
  if [ ! -f "$file" ]; then
    echo "FAIL  $file does not exist"
    status=1
    continue
  fi
  # The runtime stage starts at the last FROM line: that stage is the image the scan scans
  runtime_line=$(grep -nE "$from_line" "$file" | tail -n 1 | cut -d: -f1)
  if [ -z "$runtime_line" ]; then
    echo "FAIL  $file: no FROM line, so there is no runtime stage to check (#1242)"
    status=1
    continue
  fi
  upgrade_line=0
  busybox_line=0
  line_no=0
  while IFS= read -r line; do
    line_no=$((line_no + 1))
    [ "$line_no" -lt "$runtime_line" ] && continue
    [[ $line =~ $run_line ]] || continue
    [[ $line =~ $apk_upgrade ]] || continue
    [ "$upgrade_line" -eq 0 ] && upgrade_line=$line_no
    if [[ $line =~ $busybox_word ]]; then
      busybox_line=$line_no
      break
    fi
  done < "$file"
  if [ "$busybox_line" -gt 0 ]; then
    echo "PASS  $file:$busybox_line upgrades busybox in its runtime stage (#1242)"
    continue
  fi
  if [ "$upgrade_line" -gt 0 ]; then
    echo "FAIL  $file:$upgrade_line upgrades packages but not busybox: the image keeps busybox 1.37.0-r31 (CVE-2026-140044). Add busybox to that line: RUN apk upgrade --no-cache busybox ... (#1242)"
  else
    echo "FAIL  $file:$runtime_line runtime stage runs no apk upgrade, so it keeps busybox 1.37.0-r31 (CVE-2026-140044). Add: RUN apk upgrade --no-cache busybox libcrypto3 libssl3 (#1242)"
  fi
  status=1
done

exit "$status"
