#!/usr/bin/env bash
# devtools-guard.sh: DevTools:Enabled stays local (#713). The portal image carries the status page, so this
# guard fails when a file under deploy/azure/ mentions DevTools (either spelling, any case, comments included),
# or when deploy/compose/services.yml sets DevTools__Enabled (or DevTools:Enabled) anywhere but member-portal,
# in either compose syntax (mapping or list), or when member-portal does not set it to "true". It also fails when a
# .bicep file under deploy/azure/ gives a demo password to any setting but Identity's seed, Seed__* (#718).
# Usage: tools/ci/devtools-guard.sh [repo root]   (default: this repo; exit 0 = clean, 1 = findings, "path:line: reason" each)
# DEPLOY_AZURE_DIR and SERVICES_YML replace the two inputs (the test's fixtures).
set -uo pipefail

here=$(cd "$(dirname "$0")" && pwd)
root=${1:-$(cd "$here/../.." && pwd)} || exit 2
azure_dir=${DEPLOY_AZURE_DIR:-$root/deploy/azure}
services=${SERVICES_YML:-$root/deploy/compose/services.yml}
status=0

# 1. Azure never mentions it. A grep, not a YAML reader: a comment can become a setting, so any mention counts.
if [ -d "$azure_dir" ]; then
  while IFS= read -r file; do
    while IFS=: read -r line text; do
      echo "$file:$line: DevTools is local only (compose sets it), but deploy/azure/ mentions it: $text"
      status=1
    done < <(grep -niE 'dev[ _-]?tools' "$file")
  done < <(find "$azure_dir" -type f)
fi

# 2. The demo log-in's passwords stay local (#718): in Azure a demo password goes to Identity's seed and nowhere
#    else, so the portal can't get one under another name either. A setting is the name on its value's line or above it.
demo_value='[Vv]alue:.*demo(Medlem|Traener|Admin)Password'
setting_name="name:[[:space:]]*'([^']+)'"
if [ -d "$azure_dir" ]; then
  while IFS= read -r file; do
    setting=
    number=0
    while IFS= read -r line || [ -n "$line" ]; do
      number=$((number + 1))
      [[ $line =~ ^[[:space:]]*// ]] && continue
      if [[ $line =~ $setting_name ]]; then
        setting=${BASH_REMATCH[1]}
      fi
      if [[ $line =~ $demo_value ]] && [[ $setting != Seed__* ]]; then
        echo "$file:$number: a demo password goes to the setting '$setting': in Azure only Identity's Seed__ settings may get one"
        status=1
      fi
    done <"$file"
  done < <(find "$azure_dir" -type f -name '*.bicep')
fi

# 3. services.yml: only member-portal sets it, and it must be "true" there. A commented line is not a setting.
if [ ! -f "$services" ]; then
  echo "$services: missing"
  exit 2
fi
shopt -s nocasematch
service=none
portal_value=
in_services=0
number=0
while IFS= read -r line; do
  number=$((number + 1))
  case $line in
    services:*) in_services=1; service=none; continue ;;
  esac
  if [ "$in_services" -eq 1 ] && [ -n "$line" ] && [[ ! $line =~ ^[[:space:]] ]]; then
    in_services=0
  fi
  if [ "$in_services" -eq 1 ] && [[ $line =~ ^[[:space:]]{2}([A-Za-z0-9_-]+):[[:space:]]*$ ]]; then
    service=${BASH_REMATCH[1]}
    continue
  fi
  [[ $line =~ ^[[:space:]]*# ]] && continue
  if [ "$in_services" -eq 1 ] && [[ $line =~ devtools(__|:)enabled[[:space:]]*[:=][[:space:]]*(.*)$ ]]; then
    value=${BASH_REMATCH[2]}
    value=${value%%#*}                          # an inline comment is not part of the value
    value=${value%"${value##*[![:space:]]}"}    # trim the space before it
    if [ "$service" != "member-portal" ]; then
      echo "$services:$number: DevTools:Enabled is set on service '$service': only member-portal may set it"
      status=1
    else
      portal_value=${value#\"}
      portal_value=${portal_value%\"}
      if [ "$portal_value" != "true" ]; then
        echo "$services:$number: DevTools:Enabled on member-portal is '$value', must be \"true\""
        status=1
      fi
    fi
  fi
done <"$services"
shopt -u nocasematch

if [ -z "$portal_value" ]; then
  echo "$services: member-portal does not set DevTools__Enabled: the local stack needs the status page"
  status=1
fi

if [ "$status" -eq 0 ]; then
  echo "devtools-guard: ok"
fi
exit "$status"
