#!/usr/bin/env bash
# Raises the versions for a release (issue #342, METHODOLOGY section 2.1, docs/TECHNICAL_REFERENCE.md section 9).
# Run on the release/x.y.z branch cut from develop (prepare-release.yml does that). For each service
# src/<Service>/<Service>.csproj that changed since its newest <prefix>/vX.Y.Z tag, by the same rules as
# tools/ci/release-gate.sh (its folder, a libs/ project or file it builds with, a root build file: tools/ci/changes.sh),
# it raises <Version> from the tagged version by the bump given for it, or by the default bump. A breaking API change
# (tools/ci/oasdiff-breaking.sh) always raises MAJOR, as the gate demands. An unchanged service, or one with no tag yet
# (its first release), keeps its version. So the result passes the release gate by construction.
# It changes only .csproj files, in the working tree, and prints the release PR's body (the template, with a table
# service -> old -> new version and the oasdiff result) on stdout; the rest goes to stderr. A person checks the
# versions in that PR: the automation proposes, the PR review decides.
# Usage: tools/ci/prepare-release.sh <x.y.z> [patch|minor|major] [<service>=<patch|minor|major> ...] > body.md
#   <service> is the folder name (BookingService) or the tag prefix (bookingservice), in any case.
#   (from the repo root, with the tags fetched; Docker for oasdiff). Tests: tools/ci/prepare-release.test.sh
set -uo pipefail

usage="Usage: tools/ci/prepare-release.sh <x.y.z> [patch|minor|major] [<service>=<patch|minor|major> ...]"
die() {
  echo "::error title=Prepare release::$1" >&2
  exit 1
}
is_bump() { [[ $1 =~ ^(patch|minor|major)$ ]]; }
lower() { tr '[:upper:]' '[:lower:]' <<<"$1"; }

release=${1-}
[[ $release =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || die "The release number must be x.y.z (e.g. 1.2.0), not '$release'. $usage"
shift
default_bump=
if [ "$#" -gt 0 ] && [[ $1 != *=* ]]; then
  is_bump "$1" || die "A bump is patch, minor or major, not '$1'. $usage"
  default_bump=$1
  shift
fi
# Per-service bumps as "<prefix>=<bump>" (bash 3.2 has no associative arrays)
bumps=()
for arg in "$@"; do
  [[ $arg == *=* ]] || die "'$arg' is not <service>=<bump>. $usage"
  bump=${arg#*=}
  is_bump "$bump" || die "A bump is patch, minor or major, not '$bump' (in '$arg')."
  key=$(lower "${arg%%=*}")
  bumps+=("${key%.web}=$bump")
done

git rev-parse -q --verify "refs/tags/v$release" >/dev/null \
  && die "v$release is already tagged: choose a release number that hasn't been released."

# shellcheck source=tools/ci/changes.sh
. "$(dirname "$0")/changes.sh"
# shellcheck source=tools/ci/services.sh
. "$(dirname "$0")/services.sh"

# bump_for <prefix>: the bump given for the service, or the default one
bump_for() {
  local entry
  for entry in ${bumps[@]+"${bumps[@]}"}; do
    [ "${entry%%=*}" = "$1" ] && { echo "${entry#*=}"; return; }
  done
  echo "$default_bump"
}

# raise <version> <patch|minor|major>
raise() {
  local major minor patch
  IFS=. read -r major minor patch <<<"$1"
  case $2 in
    major) echo "$((major + 1)).0.0" ;;
    minor) echo "$major.$((minor + 1)).0" ;;
    patch) echo "$major.$minor.$((patch + 1))" ;;
  esac
}

# Pass 1: what changed, and which bump each changed service gets. Nothing is written until every input is valid.
plan=()     # "<name> <prefix> <released> <new> <tag>" per changed service
rows=()     # the table rows of the PR body
breaking=() # the oasdiff output of each breaking change, for the PR body
known=()    # every prefix, to check the per-service bumps
errors=0
error() {
  echo "::error title=Prepare release::$1" >&2
  errors=$((errors + 1))
}
while read -r name prefix version; do
  known+=("$prefix")
  csproj="src/$name/$name.csproj"
  [ -n "$version" ] || { error "$csproj has no <Version>."; continue; }
  tag=$(git tag --list "$prefix/v*" --sort=-v:refname | head -1)
  if [ -z "$tag" ]; then
    rows+=("| $name | - | $version (first release) | no $prefix/v* tag yet |")
    continue
  fi
  released=${tag#"$prefix/v"}
  shared=$(shared_changes "$tag" "$csproj")
  if git diff --quiet "$tag" HEAD -- "src/$name/" && [ -z "$shared" ]; then
    rows+=("| $name | $released | $released (unchanged) | |")
    for entry in ${bumps[@]+"${bumps[@]}"}; do
      [ "${entry%%=*}" = "$prefix" ] && error "$name is unchanged since $tag, so it keeps $released: drop its bump."
    done
    continue
  fi
  bump=$(bump_for "$prefix")
  if [ -z "$bump" ]; then
    error "$name changed since $tag: give it a bump ($prefix=patch|minor|major) or a default bump for all."
    continue
  fi
  api="no contract"
  if [ -f "contracts/openapi/$prefix.json" ]; then
    oasdiff=$(tools/ci/oasdiff-breaking.sh "$prefix" 2>&1)
    case $? in
      0) api="no breaking change since $tag" ;;
      *)
        grep -q "breaks its contract" <<<"$oasdiff" || {
          error "oasdiff did not run for $name, so its API change is unknown: $(tail -1 <<<"$oasdiff")"
          continue
        }
        api="breaking change since $tag: MAJOR"
        [ "$bump" = major ] || api="$api (instead of $bump)"
        bump=major
        breaking+=("$(printf '%s (`tools/ci/oasdiff-breaking.sh %s`):\n```\n%s\n```' "$name" "$prefix" "$(grep -v '^::' <<<"$oasdiff")")")
        ;;
    esac
  fi
  new=$(raise "$released" "$bump")
  because=""
  [ -z "$shared" ] || because=", shared code changed: ${shared% }"
  rows+=("| $name | $released | $new | $bump$because; $api |")
  plan+=("$name $prefix $released $new $tag")
done < <(services)

for arg in "$@"; do
  key=$(lower "${arg%%=*}")
  case " ${known[*]-} " in
    *" ${key%.web} "*) ;;
    *) error "No service ${arg%%=*} (src/<Service>/<Service>.csproj); the services are: ${known[*]-}." ;;
  esac
done
[ "$errors" -eq 0 ] || exit 1
[ "${#plan[@]}" -gt 0 ] || die "Nothing changed since the services' tags, so release $release would raise no version."

# Pass 2: raise the versions (portable: no sed -i)
for entry in "${plan[@]}"; do
  read -r name prefix released new tag <<<"$entry"
  csproj="src/$name/$name.csproj"
  sed "s:<Version>[^<]*</Version>:<Version>$new</Version>:" "$csproj" >"$csproj.tmp" && mv "$csproj.tmp" "$csproj"
  echo "$name: $released -> $new (since $tag)" >&2
done

cat <<BODY
## What changed and why
Raises the versions for release $release: each service that changed since its last tag gets a higher \`<Version>\`, by the bump chosen when the release was prepared, and MAJOR after a breaking API change (\`tools/ci/prepare-release.sh\`, #342). Check the versions before you approve; the release gate checks them again.

| Service | Old (tag) | New | Bump, why |
|---|---|---|---|
$(printf '%s\n' "${rows[@]}")
BODY
if [ "${#breaking[@]}" -gt 0 ]; then
  printf '\nThe breaking API changes, from oasdiff:\n\n'
  printf '%s\n\n' "${breaking[@]}"
fi
cat <<'BODY'

## Tests
- [ ] The change started with a failing test (or executable acceptance check)
- [x] No existing test was changed or removed
This branch only raises versions in `.csproj` files; the changes were tested in their own PRs into develop.
BODY
