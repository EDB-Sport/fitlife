#!/usr/bin/env bash
# The 12-hour sweep (issues #651, #918): stops the container group left running in every FitLife subscription, since a
# deploy can land in any Enabled one of AZURE_SUBSCRIPTION_IDS or in one named by hand (#654), and that subscription can
# turn Warned or PastDue later while the group keeps running and costing.
#   azure-sweep.sh <AZURE_SUBSCRIPTION_IDS> <resource group> [container group, default fitlife]
# For each id in the comma-separated list it first logs in with that subscription's own sweep identity
# (tools/ci/azure-login.sh with the azure-sweep environment's AZURE_CLIENT_IDS, #1387); a subscription with no identity
# there, or whose identity can't log in, is named and skipped. For each that can still run resources (`az account list
# --all`: Enabled, Warned or PastDue, so anything but Disabled or Deleted; a deploy picks only Enabled ones), it sets
# that subscription, reads the group's state and when the last deploy finished, and takes tools/ci/azure-stop-plan.sh's
# sweep decision: stop the group, or skip it. Each subscription and its decision go to the run log. A Disabled
# (used-up credit) or Deleted subscription, or one the identity can't see, is named and skipped. A failure in one subscription
# doesn't stop the sweep of the next, but fails the run at the end, and so does a run that checked no subscription.
# Exit code 0 when every subscription that can run resources was checked. Tests: tools/ci/azure-sweep.test.sh.
set -uo pipefail

here=$(cd "$(dirname "$0")" && pwd)
list=${1-}
resource_group=${2-}
container_group=${3:-fitlife}

if [ -z "${list//[ ,]/}" ]; then
  echo "::error::No subscription to sweep: set the repository variable AZURE_SUBSCRIPTION_IDS" >&2
  exit 1
fi
if [ -z "$resource_group" ]; then
  echo "::error::No resource group to sweep: set the repository variable AZURE_RESOURCE_GROUP" >&2
  exit 1
fi

# sweep_one <subscription>: the decision for the group in that subscription, and the stop when it says so.
# The state is "Missing" when the group doesn't exist: only az's "not found" answer (ResourceNotFound,
# ResourceGroupNotFound) says so. Any other error, such as a missing role or a throttled call, fails this subscription,
# so a group the identity can't read is never taken as nothing to stop (#947). The last deploy is the newest fitlife-<run> deployment
# (deploy.yml names them so); its timestamp is when it finished.
sweep_one() {
  local id=$1 state finished finished_at="" decision show_error
  az account set --subscription "$id" || return 1
  show_error=$(mktemp)
  if ! state="$(az container show --resource-group "$resource_group" --name "$container_group" \
    --query instanceView.state --output tsv 2>"$show_error")"; then
    if grep -qE 'ResourceNotFound|ResourceGroupNotFound' "$show_error"; then
      state=Missing
    else
      cat "$show_error" >&2; rm -f "$show_error"
      return 1
    fi
  fi
  rm -f "$show_error"
  finished="$(az deployment group list --resource-group "$resource_group" \
    --query "max_by([?starts_with(name, 'fitlife-')], &properties.timestamp).properties.timestamp" --output tsv)" || return 1
  if [ -n "$finished" ]; then
    finished_at="$(date -d "$finished" +%s)" || return 1
  fi
  decision="$("$here/azure-stop-plan.sh" sweep "$state" "$finished_at" "$(date +%s)")" || return 1
  echo "::notice title=azure-sweep $id::$decision"
  if [[ $decision == stop:* ]]; then
    az container stop --resource-group "$resource_group" --name "$container_group" || return 1
    echo "::notice title=Container group stopped::$resource_group/$container_group in $id stopped at $(date -u +%Y-%m-%dT%H:%M:%SZ)."
  fi
}

checked=0
failed=0
IFS=, read -ra ids <<<"$list"
for id in "${ids[@]}"; do
  id=$(tr -d '[:space:]' <<<"$id")
  [ -n "$id" ] || continue
  # Each subscription with its own sweep identity (#1387): one whose identity is gone with it doesn't block the next
  login_error=$("$here/azure-login.sh" "$id" 2>&1 >/dev/null)
  case $? in
    0) ;;
    3) echo "::notice title=azure-sweep $id::skip: no identity for this subscription in AZURE_CLIENT_IDS"; continue ;;
    *) echo "::warning title=azure-sweep $id::skip: the sweep identity can't log in: ${login_error//$'\n'/ }"; continue ;;
  esac
  accounts=$(az account list --all --query "[].[id,state]" --output tsv) || { failed=1; continue; }
  state=$(awk -F'\t' -v id="$id" '$1 == id { print $2; exit }' <<<"$accounts")
  case "$state" in
    Disabled | Deleted | '')
      echo "::notice title=azure-sweep $id::skip: the subscription is ${state:-not visible to the sweep identity}"
      continue
      ;;
  esac
  checked=$((checked + 1))
  if ! sweep_one "$id"; then
    echo "::error title=azure-sweep $id::the sweep failed in this subscription; the others are still checked"
    failed=1
  fi
done

if (( checked == 0 )); then
  echo "::error::The sweep checked no subscription: no Enabled subscription in AZURE_SUBSCRIPTION_IDS (nor a Warned or PastDue one) is visible to the sweep identity" >&2
  exit 1
fi
exit "$failed"
