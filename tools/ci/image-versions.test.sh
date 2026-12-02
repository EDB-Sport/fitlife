#!/usr/bin/env bash
# Tests for tools/ci/image-versions.sh (issue #275), on throwaway trees: every image reference is a full
# version (or a digest), and the same image has the same version in Dockerfiles, compose files, Bicep and
# Testcontainers builders. The .NET runtime image (aspnet) may float (ADR 004).
# Usage: tools/ci/image-versions.test.sh   (exit code 0 = all cases pass)
. "$(dirname "${BASH_SOURCE[0]}")/test-report.sh"
set -uo pipefail

check="$(cd "$(dirname "$0")" && pwd)/image-versions.sh"
failures=0
tmp_root=$(mktemp -d)
trap 'rm -rf "$tmp_root"' EXIT
root=""

# fresh: an empty tree with the places the check reads
fresh() {
  root=$(mktemp -d "$tmp_root/tree.XXXXXX")
  mkdir -p "$root/deploy/compose" "$root/deploy/azure" "$root/src/Svc" "$root/tests/Svc.IntegrationTests"
}
compose() { printf 'services:\n  db:\n    image: %s\n' "$1" > "$root/deploy/compose/${2:-infrastructure.yml}"; }
bicep() { printf "param %s string = '%s'\n" "$1" "$2" > "$root/deploy/azure/main.bicep"; }
dockerfile() { printf '%s\n' "$@" > "$root/src/Svc/Dockerfile"; }
csharp() { printf 'var c = new MongoDbBuilder("%s").Build();\n' "$1" > "$root/tests/Svc.IntegrationTests/DbTests.cs"; }
# csharp_override: an image an environment variable can override, on one line, or on two as in NotificationService (#315)
csharp_override() { printf 'var c = new MongoDbBuilder(env["MONGO_IMAGE"] ?? "%s").Build();\n' "$1" > "$root/tests/Svc.IntegrationTests/SetUp.cs"; }
csharp_override_two_lines() {
  printf 'var c = new MongoDbBuilder(\n    new ConfigurationBuilder().AddEnvironmentVariables().Build()["MONGO_IMAGE"] ?? "%s").Build();\n' "$1" \
    > "$root/tests/Svc.IntegrationTests/Infrastructure.cs"
}
# csharp_const: the image constant a shared Testcontainers helper builds from (#1073)
csharp_const() { printf 'public const string DefaultImage = "%s";\n' "$1" > "$root/tests/Svc.IntegrationTests/Images.cs"; }

# expect_versions <0|1> <description> [grep pattern for the output]
expect_versions() {
  local want=$1 desc=$2 pattern=${3:-} out status
  out=$("$check" "$root" 2>&1)
  status=$?
  if [ "$status" -eq "$want" ] && { [ -z "$pattern" ] || grep -qE -- "$pattern" <<<"$out"; }; then
    pass "$desc"
  else
    fail "$desc (exit $status, wanted $want; pattern: ${pattern:-none})"
    sed 's/^/        /' <<<"$out"
  fi
}

fresh
expect_versions 0 "an empty tree passes"

fresh; compose 'mongo:8.0.38'; bicep mongoImage 'mongo:8.0.38'; csharp 'mongo:8.0.38'
dockerfile 'FROM mcr.microsoft.com/dotnet/sdk:10.0.203-alpine3.23 AS build' 'FROM build AS publish' 'FROM scratch'
expect_versions 0 "full versions, the same everywhere, pass (stage names and scratch are not images)"

fresh; compose 'mongo:8'
expect_versions 1 "a major-only tag in compose fails, naming file, line and image" 'deploy/compose/infrastructure.yml:3.*mongo:8'

fresh; dockerfile 'FROM mongo:8'
expect_versions 1 "a major-only tag in a Dockerfile fails" 'src/Svc/Dockerfile:1.*mongo:8'

fresh; dockerfile 'FROM --platform=$BUILDPLATFORM mongo:8 AS x'
expect_versions 1 "a FROM with a --platform flag is still checked" 'mongo:8'

fresh; bicep mongoImage 'mongo:8'
expect_versions 1 "a major-only tag in a Bicep image parameter fails" 'deploy/azure/main.bicep:1.*mongo:8'

fresh; csharp 'mongo:8'
expect_versions 1 "a major-only tag in a Testcontainers builder fails" 'tests/Svc.IntegrationTests/DbTests.cs:1.*mongo:8'

fresh; compose 'mongo'
expect_versions 1 "an image without a tag fails" 'mongo'

fresh; compose 'mongo:latest'
expect_versions 1 "latest fails" 'mongo:latest'

fresh; compose '${MONGO_IMAGE:-mongo:8}'
expect_versions 1 "a compose default value is checked" 'mongo:8'

fresh; compose '${MONGO_IMAGE:-mongo:8.0.38}'; csharp 'mongo:8.0.38'
expect_versions 0 "a full-version compose default passes"

fresh; compose 'mongo@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef'
expect_versions 0 "a digest passes"

fresh; compose 'rabbitmq:4.4.1-management'
expect_versions 0 "a full version with a suffix passes"

fresh; compose 'mongo:8.0.38'; csharp 'mongo:7.0.48'
expect_versions 1 "mongo:7.0.48 against mongo:8.0.38 fails (the PR #199 case), naming both files and versions" \
  'mongo.*7\.0\.48.*8\.0\.38|mongo.*8\.0\.38.*7\.0\.48'
fresh; compose 'mongo:8.0.38'; csharp 'mongo:7.0.48'
out=$("$check" "$root" 2>&1)
if grep -q 'DbTests.cs:1' <<<"$out" && grep -q 'infrastructure.yml:3' <<<"$out"; then
  echo "PASS  the version mismatch names both files and lines"
else
  echo "FAIL  the version mismatch names both files and lines"; sed 's/^/        /' <<<"$out"; failures=$((failures + 1))
fi

fresh; compose 'mongo:8.0.38'; csharp_override 'mongo:7.0.48'
expect_versions 1 "an env override default (Builder(env[...] ?? \"mongo:7.0.48\")) against mongo:8.0.38 fails, naming file, line and both versions (#315)"   'tests/Svc.IntegrationTests/SetUp.cs:1.*7\.0\.48.*8\.0\.38|tests/Svc.IntegrationTests/SetUp.cs:1.*8\.0\.38.*7\.0\.48|7\.0\.48.*8\.0\.38.*SetUp.cs:1'

fresh; compose 'mongo:8.0.38'; csharp_override 'mongo:8.0.38'
expect_versions 0 "an env override default on the same version passes (#315)" 'image-versions: 2 image reference\(s\) checked'

fresh; compose 'mongo:8.0.38'; csharp_override_two_lines 'mongo:7.0.48'
expect_versions 1 "an env override default on the line after the builder call is checked too (#315)" 'Infrastructure.cs:2.*7\.0\.48|7\.0\.48.*Infrastructure.cs:2'

fresh; csharp_override 'mongo:8'
expect_versions 1 "an env override default is held to rule 1 (full version) (#315)" 'SetUp.cs:1.*mongo:8'

fresh; compose 'mongo:8.0.38'; csharp_const 'mongo:8.0.38'
expect_versions 0 "an image constant on the same version passes (#1073)" 'image-versions: 2 image reference\(s\) checked'

fresh; compose 'mongo:8.0.38'; csharp_const 'mongo:7.0.48'
expect_versions 1 "an image constant against compose on another version fails, naming file, line and both versions (#1073)" \
  'Images.cs:1.*7\.0\.48.*8\.0\.38|Images.cs:1.*8\.0\.38.*7\.0\.48'

fresh; csharp_const 'mongo:8'
expect_versions 1 "an image constant is held to rule 1 (full version) (#1073)" 'Images.cs:1.*mongo:8'

fresh; printf 'public const string ServicePassword = "mongo:8";\n' > "$root/tests/Svc.IntegrationTests/Other.cs"
expect_versions 0 "a const that is not an image is not read (#1073)" 'image-versions: 0 image reference'

fresh; printf 'var name = settings["Name"] ?? "mongo:7";\n' > "$root/tests/Svc.IntegrationTests/Other.cs"
expect_versions 0 "a ?? default outside a builder call is not an image"

# Builders that aren't Testcontainers: WebApplicationFactory's WithWebHostBuilder, StringBuilder (review on PR #426)
fresh; printf '%s\n' \
  'using var f = app.WithWebHostBuilder(host => host' \
  '    .UseSetting("Vault:Address", url ?? "http://vault.test"));' \
  'var n = new StringBuilder(64);' \
  '    var s = name ?? "localhost:5000");' \
  'var c = new ConfigurationBuilder(' \
  '    ).Build()["X"] ?? "x:y");' > "$root/tests/Svc.IntegrationTests/Other.cs"
expect_versions 0 "a ?? default in WithWebHostBuilder, StringBuilder or ConfigurationBuilder is not an image" 'image-versions: 0 image reference'

fresh; compose 'mongo:8.0.38'; bicep mongoImage 'mongo:8.0.39'
expect_versions 1 "compose against Bicep on different versions fails" '8\.0\.38.*8\.0\.39|8\.0\.39.*8\.0\.38'

fresh; compose 'nginx:1.30.7-alpine' a.yml; compose 'nginx:1.30.7' b.yml
expect_versions 1 "the same version with another suffix counts as another version" 'nginx'

fresh; dockerfile 'FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine'
expect_versions 0 "the aspnet runtime image may float (ADR 004)"

fresh; dockerfile 'FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine'; printf 'FROM mcr.microsoft.com/dotnet/aspnet:10.0.7-alpine3.23\n' > "$root/src/Svc/Dockerfile.b"
expect_versions 0 "aspnet on two versions passes too"

fresh; dockerfile 'FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine'
expect_versions 1 "the sdk image may not float" 'sdk:10.0-alpine'

fresh; printf "param serviceImage = 'albertarnason/bookingservice'\nparam serviceImageTag = '0.1.0'\n" > "$root/deploy/azure/main.bicepparam"
expect_versions 0 "a Bicep image parameter whose version is in <name>Tag passes"

fresh; compose 'fitlife/bookingservice:local'
expect_versions 0 "an image built from this repo (fitlife/...) is not checked"

fresh; compose 'mongo:8'; compose 'mongo:9' other.yml
expect_versions 1 "every failure is reported, not just the first" 'mongo:9'

fresh; compose 'mongo:8.0.38'
expect_versions 0 "a compose file under deploy/ is read once: one reference, not two" 'image-versions: 1 image reference\(s\) checked'

fresh; compose 'albertarnason/bookingservice:develop' compose.develop.yml
expect_versions 0 "the :develop tag passes in compose.develop.yml (#340)"

fresh; compose 'albertarnason/bookingservice:develop' services.yml
expect_versions 1 ":develop fails in any other compose file" 'services.yml:3.*develop'

fresh; compose 'albertarnason/bookingservice:sha-1a2b3c4' compose.develop.yml
expect_versions 1 "only :develop is allowed in compose.develop.yml, not another floating tag" 'sha-1a2b3c4'

fresh; compose 'mongo:8' compose.develop.yml
expect_versions 1 "compose.develop.yml may not float a third-party image" 'mongo:8'

# The real tree passes (the issue: today's develop passes, or the PR fixes what it finds).
if out=$("$check" 2>&1); then
  echo "PASS  the repository passes"
else
  echo "FAIL  the repository passes"; sed 's/^/        /' <<<"$out"; failures=$((failures + 1))
fi

[ "$failures" -eq 0 ] || exit 1
