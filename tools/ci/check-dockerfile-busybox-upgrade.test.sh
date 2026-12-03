#!/usr/bin/env bash
# Tests for tools/ci/check-dockerfile-busybox-upgrade.sh (#1242). Fixture Dockerfiles cover the good and the bad
# shapes; the last case runs the check on the repo's own service Dockerfiles, so a service whose runtime stage stops
# upgrading busybox fails here.
# Usage: tools/ci/check-dockerfile-busybox-upgrade.test.sh   (exit code 0 = every case passes)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../.." && pwd)
script="$here/check-dockerfile-busybox-upgrade.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
failures=0

# expect_check <want exit> <case name> <Dockerfile> [<regex the output must match>]
expect_check() {
  local want=$1 name=$2 file=$3 pattern=${4-} out status
  out=$("$script" "$file" 2>&1)
  status=$?
  if [ "$status" = "$want" ] && { [ -z "$pattern" ] || grep -qE -- "$pattern" <<<"$out"; }; then
    pass "$name"
  else
    fail "$name (exit $status, want $want${pattern:+, output matching $pattern})"
    test_report_tail output "$out"
  fi
}

# The runtime stage upgrades busybox: passes
good="$work/good.Dockerfile"
cat > "$good" <<'EOF'
FROM mcr.microsoft.com/dotnet/sdk:10.0.203-alpine3.23 AS build
RUN dotnet publish src/Svc/Svc.csproj -c Release -o /app/publish
FROM mcr.microsoft.com/dotnet/aspnet:10.0.15-alpine3.24 AS runtime
WORKDIR /app
RUN apk upgrade --no-cache busybox libcrypto3 libssl3
USER $APP_UID
EOF

# The #1013 line without busybox: the CVE is still in the image
missing="$work/missing-busybox.Dockerfile"
cat > "$missing" <<'EOF'
FROM mcr.microsoft.com/dotnet/aspnet:10.0.15-alpine3.24 AS runtime
WORKDIR /app
RUN apk upgrade --no-cache libcrypto3 libssl3
USER $APP_UID
EOF

# busybox upgraded in the build stage only: the build stage ships nothing, the runtime image still has r31
build_only="$work/build-only.Dockerfile"
cat > "$build_only" <<'EOF'
FROM mcr.microsoft.com/dotnet/sdk:10.0.203-alpine3.23 AS build
RUN apk upgrade --no-cache busybox libcrypto3 libssl3
RUN dotnet publish src/Svc/Svc.csproj -c Release -o /app/publish
FROM mcr.microsoft.com/dotnet/aspnet:10.0.15-alpine3.24 AS runtime
WORKDIR /app
RUN apk upgrade --no-cache libcrypto3 libssl3
USER $APP_UID
EOF

# No apk upgrade at all in the runtime stage
no_upgrade="$work/no-upgrade.Dockerfile"
cat > "$no_upgrade" <<'EOF'
FROM mcr.microsoft.com/dotnet/aspnet:10.0.15-alpine3.24 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
USER $APP_UID
EOF

# busybox in a comment only: a comment upgrades nothing
comment_only="$work/comment-only.Dockerfile"
cat > "$comment_only" <<'EOF'
FROM mcr.microsoft.com/dotnet/aspnet:10.0.15-alpine3.24 AS runtime
# busybox stays on 1.37.0-r31 (CVE-2026-140044) unless this line names it
RUN apk upgrade --no-cache libcrypto3 libssl3
EOF

# busybox-binsh is another package: naming it does not upgrade busybox
binsh_only="$work/binsh-only.Dockerfile"
cat > "$binsh_only" <<'EOF'
FROM mcr.microsoft.com/dotnet/aspnet:10.0.15-alpine3.24 AS runtime
RUN apk upgrade --no-cache busybox-binsh libcrypto3 libssl3
EOF

# The last FROM is the runtime stage even when it has no name
unnamed="$work/unnamed.Dockerfile"
cat > "$unnamed" <<'EOF'
FROM mcr.microsoft.com/dotnet/sdk:10.0.203-alpine3.23 AS build
RUN dotnet publish src/Svc/Svc.csproj -c Release -o /app/publish
FROM mcr.microsoft.com/dotnet/aspnet:10.0.15-alpine3.24
RUN apk upgrade --no-cache busybox libcrypto3 libssl3
EOF

# Dockerfile keywords are case-insensitive
lowercase="$work/lowercase.Dockerfile"
cat > "$lowercase" <<'EOF'
from mcr.microsoft.com/dotnet/aspnet:10.0.15-alpine3.24 as runtime
run apk upgrade --no-cache busybox libcrypto3 libssl3
EOF

# No FROM line: there is no runtime stage to check
no_from="$work/no-from.Dockerfile"
cat > "$no_from" <<'EOF'
RUN apk upgrade --no-cache busybox libcrypto3 libssl3
EOF

expect_check 0 "the runtime stage upgrades busybox: passes" "$good"
expect_check 1 "the runtime stage upgrades libcrypto3 and libssl3 but not busybox: fails, naming the line and the fix" \
  "$missing" 'missing-busybox\.Dockerfile:3 .*busybox.*RUN apk upgrade --no-cache busybox'
expect_check 1 "busybox upgraded in the build stage only: fails" "$build_only" 'build-only\.Dockerfile:6 .*busybox'
expect_check 1 "the runtime stage runs no apk upgrade: fails, naming the line and the fix" \
  "$no_upgrade" 'no-upgrade\.Dockerfile:1 .*apk upgrade'
expect_check 1 "busybox in a comment only: fails" "$comment_only" 'comment-only\.Dockerfile:3 .*busybox'
expect_check 1 "busybox-binsh named instead of busybox: fails" "$binsh_only" 'binsh-only\.Dockerfile:2 .*busybox'
expect_check 0 "the last FROM is the runtime stage, named or not: passes" "$unnamed"
expect_check 0 "lower-case from and run lines are checked too: passes" "$lowercase"
expect_check 1 "no FROM line at all: fails" "$no_from" 'no-from\.Dockerfile: .*FROM'

# The tests' fixture repo: no Dockerfiles at all
mkdir -p "$work/empty"
out=$(REPO_ROOT="$work/empty" "$script" 2>&1)
status=$?
if [ "$status" = 1 ] && grep -qE 'no Dockerfiles found' <<<"$out"; then
  pass "a tree with no src/*/Dockerfile: fails, saying so"
else
  fail "a tree with no src/*/Dockerfile: fails, saying so (exit $status)"
  test_report_tail output "$out"
fi

if "$script" >/dev/null 2>&1; then
  pass "every service Dockerfile in the repo upgrades busybox in its runtime stage"
else
  fail "every service Dockerfile in the repo upgrades busybox in its runtime stage"
  "$script" 2>&1 | sed 's/^/      /'
fi

[ "$failures" -eq 0 ] || exit 1
