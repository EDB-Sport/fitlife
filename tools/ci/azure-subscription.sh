#!/usr/bin/env bash
# Which Azure subscription a deploy uses (issues #654, #1387), so a deploy keeps working when one subscription's credit
# runs out or expires, and logs in to it with its own identity.
#   azure-subscription.sh <subscription input> <AZURE_SUBSCRIPTION_IDS>
# Prints one subscription id, and leaves az logged in with that subscription's identity (tools/ci/azure-login.sh, which
# reads AZURE_CLIENT_IDS and AZURE_TENANT_ID). A subscription input that isn't empty wins. Otherwise it goes through the
# comma-separated list in order: a subscription with no identity in AZURE_CLIENT_IDS, whose identity can't log in, or
# whose state isn't Enabled (`az account list --all`) is skipped for the next one. An Azure for Students subscription
# whose credit is used up is Disabled; one whose 12 months are over is Warned (read-only). With none left it fails
# and lists each id with what it saw. Exit code 0 for an id, 1 when there is none. Tests: tools/ci/azure-subscription.test.sh.
set -uo pipefail

here=$(cd "$(dirname "$0")" && pwd)
input=${1-}
list=${2-}

if [ -n "$input" ]; then
  "$here/azure-login.sh" "$input" || exit 1
  echo "$input"
  exit 0
fi
if [ -z "${list//[ ,]/}" ]; then
  echo "::error::No subscription to deploy to: set the repository variable AZURE_SUBSCRIPTION_IDS or give the subscription input" >&2
  exit 1
fi

seen=()
IFS=, read -ra ids <<<"$list"
for id in "${ids[@]}"; do
  id=$(tr -d '[:space:]' <<<"$id")
  [ -n "$id" ] || continue
  "$here/azure-login.sh" "$id" 2>/dev/null
  case $? in
    0) ;;
    3) seen+=("$id no identity in AZURE_CLIENT_IDS"); continue ;;
    *) seen+=("$id the deploy identity can't log in"); continue ;;
  esac
  if ! accounts=$(az account list --all --query "[].[id,state]" --output tsv); then
    seen+=("$id az account list failed")
    continue
  fi
  state=$(awk -F'\t' -v id="$id" '$1 == id { print $2; exit }' <<<"$accounts")
  if [ "$state" = Enabled ]; then
    echo "$id"
    exit 0
  fi
  seen+=("$id ${state:-not visible to the deploy identity}")
done

summary=$(printf '%s, ' "${seen[@]}")
echo "::error::No Enabled subscription in AZURE_SUBSCRIPTION_IDS: ${summary%, }" >&2
exit 1
