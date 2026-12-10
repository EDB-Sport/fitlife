#!/usr/bin/env bash
# Checks that a service Dockerfile keeps the NuGet restore layer apart from the source (#357). Before `dotnet restore`
# only the restore inputs may be copied: project files, packages.lock.json, global.json and the Directory.* build props
# and targets. A change to a .cs file then leaves the restore layer cached, so a rebuild doesn't download NuGet packages.
# A restore that can't run first (MemberPortal.Web: its lock file needs the whole project folder, #374) is allowed
# when it has a BuildKit cache mount and the project's whole folder is copied before it: the packages then survive a
# source change, so nothing is downloaded again. Any other restore is checked in full with or without the mount (#673):
# the five service Dockerfiles have the mount, and one source file copied before their restore still fails.
# It also checks that the restore layer has all it needs (#420): the .csproj and packages.lock.json of every project
# the restored project references, directly, through another project, or through Directory.Build.props (the
# analyzer project). A missing one only showed up later as NETSDK1004 in api-tests (#418).
# Such a restore-first Dockerfile also copies the two files of every other lib in libs/, referenced or not (#788): a new
# reference then needs no Dockerfile change, and only a new lib does.
# No Dockerfile copies tools/Analyzers/ (or tools/) whole, wherever the line stands, mount or not (#709): the analyzer
# tests are no part of an image, and a change to them would invalidate the layers from that COPY on.
# Usage: tools/ci/check-dockerfile-restore-order.sh [Dockerfile...]   (default: src/*/Dockerfile)
#        REPO_ROOT=<dir> reads the project files from another tree (the tests' fixture repo)
# Tests: tools/ci/check-dockerfile-restore-order.test.sh
set -uo pipefail

root=$(cd "$(dirname "$0")/../.." && pwd)
projects_root=${REPO_ROOT:-$root}

# normalize <path>: a/b/../c -> a/c, and drops ./
normalize() {
  local part out=()
  local IFS=/
  for part in $1; do
    case $part in
      '' | .) ;;
      ..) [ ${#out[@]} -gt 0 ] && out=("${out[@]:0:${#out[@]}-1}") ;;
      *) out+=("$part") ;;
    esac
  done
  echo "${out[*]}"
}

# references <file, repo-relative>: the projects its ProjectReferences name, repo-relative
references() {
  local dir inc
  dir=$(dirname "$1")
  { grep -oE '<ProjectReference[^>]*Include="[^"]+"' "$projects_root/$1" 2>/dev/null || true; } |
    sed -E 's/.*Include="([^"]+)"/\1/' | while IFS= read -r inc; do
      inc=${inc//\\//}
      case $inc in
        '$(RepoRoot)'*) inc=${inc#'$(RepoRoot)'} ;;
        '$(MSBuildThisFileDirectory)'*) inc="$dir/${inc#'$(MSBuildThisFileDirectory)'}" ;;
        *) inc="$dir/$inc" ;;
      esac
      normalize "$inc"
    done
}

# closure <project, repo-relative>: the project and everything it needs restored, one per line
closure() {
  local queue=("$1") seen=" $1 " project ref implicit
  implicit=$(references Directory.Build.props)
  while [ ${#queue[@]} -gt 0 ]; do
    project=${queue[0]}
    queue=("${queue[@]:1}")
    echo "$project"
    for ref in $(references "$project") $implicit; do
      [ "$ref" = "$project" ] && continue
      [[ $seen == *" $ref "* ]] && continue
      seen+="$ref "
      queue+=("$ref")
    done
  done
}
shopt -s nullglob
if [ $# -eq 0 ]; then
  set -- "$root"/src/*/Dockerfile
fi
if [ $# -eq 0 ]; then
  echo "FAIL  no Dockerfiles found under src/*/"
  exit 1
fi

restore_input='(\.csproj|packages\.lock\.json|global\.json|Directory\.(Build|Packages)\.(props|targets))$'
restore_run='^[[:space:]]*RUN[[:space:]].*dotnet[[:space:]]+restore([[:space:]]|$)'
copy_line='^[[:space:]]*COPY[[:space:]]'
# tools or tools/Analyzers as a source: a word that another word follows, so not the destination
wide_analyzers='^[[:space:]]*COPY[[:space:]]+([^[:space:]]+[[:space:]]+)*(\./)?tools(/Analyzers)?/?[[:space:]]+[^[:space:]]'
status=0

for file in "$@"; do
  while IFS=: read -r wide_line _; do
    echo "FAIL  $file:$wide_line copies tools/Analyzers/ whole, tests included. Write: COPY tools/Analyzers/Team.Analyzers/ tools/Analyzers/Team.Analyzers/ (#709)"
    status=1
  done < <(grep -nE "$wide_analyzers" "$file")
  restore_text=$(grep -E -m1 "$restore_run" "$file")
  if [ -z "$restore_text" ]; then
    echo "FAIL  $file has no dotnet restore, so the check can't see the restore layer (#357)"
    status=1
    continue
  fi
  restored=$(sed -E 's/.*dotnet[[:space:]]+restore[[:space:]]+([^[:space:]]+\.csproj).*/\1/' <<<"$restore_text")
  restored=$(normalize "$restored")
  # The mount excuses a restore that comes after the project's whole folder (#374), nothing else: any other restore is
  # checked in full with or without it (#673), so a mount doesn't hide a stray source file or a missing project file.
  has_mount=false
  if [[ "$restore_text" == *--mount=type=cache* ]]; then
    has_mount=true
  fi
  stray=() # "<line> <source>" for each source copied before the restore that isn't a restore input
  file_failed=0
  line_no=0
  copied=" "
  while IFS= read -r line || [ -n "$line" ]; do
    line_no=$((line_no + 1))
    [[ "$line" =~ $restore_run ]] && break
    if [[ "$line" =~ $copy_line ]]; then
      read -r -a words <<< "$line"
      # words[0] is COPY, then flags (--chown=…), then sources, then the destination
      sources=()
      for ((i = 1; i < ${#words[@]} - 1; i++)); do
        [[ "${words[i]}" == --* ]] && continue
        sources+=("${words[i]}")
      done
      for src in "${sources[@]}"; do
        copied+="$(normalize "$src") "
        [[ "$src" =~ $restore_input ]] || stray+=("$line_no $src")
      done
    fi
  done < "$file"

  # The restore has the mount and comes after the project's whole folder: excused (#374), the packages survive a code change
  if $has_mount && [[ "$restored" == *.csproj && $copied == *" $(dirname "$restored") "* ]]; then
    echo "PASS  $file restores with a BuildKit cache mount (#374)"
    continue
  fi
  if [ ${#stray[@]} -gt 0 ]; then
    for entry in "${stray[@]}"; do
      echo "FAIL  $file:${entry%% *} copies ${entry#* } before dotnet restore. Only project files, packages.lock.json and the Directory.* build files may come first (#357)"
    done
    file_failed=1
    status=1
  fi

  # Every project the restored one needs must have its project file and lock file in the restore layer (#420)
  if [[ "$restored" == *.csproj && -f "$projects_root/$restored" ]]; then
    for project in $(closure "$restored"); do
      dir=$(dirname "$project")
      for needed in "$project" "$dir/packages.lock.json"; do
        if [[ $copied != *" $needed "* ]]; then
          echo "FAIL  $file restores $restored, which needs $needed, but it isn't copied before dotnet restore. Add: COPY $project $dir/packages.lock.json $dir/ (#420)"
          file_failed=1
          status=1
          break
        fi
      done
    done
  fi

  # Every lib, referenced or not (#788). Skipped after the #420 failure above, which already names a line to add.
  if [[ "$file_failed" = 0 && "$restored" == *.csproj && -f "$projects_root/$restored" ]]; then
    for project in "$projects_root"/libs/*/*.csproj; do
      project=${project#"$projects_root"/}
      dir=$(dirname "$project")
      if [[ $copied != *" $project "* || $copied != *" $dir/packages.lock.json "* ]]; then
        echo "FAIL  $file doesn't copy $project and its lock file before dotnet restore. Every service Dockerfile copies every lib's. Add: COPY $project $dir/packages.lock.json $dir/ (#788)"
        file_failed=1
        status=1
      fi
    done
  fi

  [ "$file_failed" = 0 ] && echo "PASS  $file restores before it copies source"
done

exit "$status"
