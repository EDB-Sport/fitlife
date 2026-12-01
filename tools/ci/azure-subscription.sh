#!/usr/bin/env bash
# Which Azure subscription a deploy uses (issue #654), so a deploy keeps working when one subscription's credit runs out.
#   azure-subscription.sh <subscription input> <AZURE_SUBSCRIPTION_IDS>
# Prints one subscription id. A subscription input that isn't empty wins. Otherwise it is the first id in the
# comma-separated list whose state is Enabled for the logged-in identity (`az account list --all`). An Azure for Students
# subscription whose credit is used up is Disabled. With none Enabled it fails and lists each id with the state it saw.
# Exit code 0 for an id, 1 when there is none. Tests: tools/ci/azure-subscription.test.sh.
set -uo pipefail

input=${1-}
list=${2-}

if [ -n "$input" ]; then
  echo "$input"
  exit 0
fi
if [ -z "${list//[ ,]/}" ]; then
  echo "::error::No subscription to deploy to: set the repository variable AZURE_SUBSCRIPTION_IDS or give the subscription input" >&2
  exit 1
fi

accounts=$(az account list --all --query "[].[id,state]" --output tsv) || exit 1

seen=()
IFS=, read -ra ids <<<"$list"
for id in "${ids[@]}"; do
  id=$(tr -d '[:space:]' <<<"$id")
  [ -n "$id" ] || continue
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
