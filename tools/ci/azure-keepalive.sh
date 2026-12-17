#!/usr/bin/env bash
# Keeps FitLife up around the clock (azure-keepalive.yml) in exactly one subscription: the first Enabled one in
# AZURE_SUBSCRIPTION_IDS whose deploy identity logs in and whose credit isn't (nearly) used up.
#   azure-keepalive.sh <AZURE_SUBSCRIPTION_IDS> <resource group> [container group, default fitlife]
# The credit: AZURE_CREDITS lists `<subscription>=<amount>@<YYYY-MM-DD>` (comma-separated; the amount in the billing
# currency, the date the credit started). A listed subscription whose spend since that date (Cost Management, the
# identity needs Cost Management Reader on the subscription) is within AZURE_CREDIT_MARGIN (default 150, about four days
# of running; GitHub runs schedules here hours late and the cost data lags up to a day) of the amount is used up: its group is deleted and the next subscription becomes active. The switch comes
# while the old subscription is still Enabled, so the delete frees the DNS label edb-fitlife and the URL stays the same.
# A failed cost query is a warning and never a switch.
# In that active subscription: a Running group whose /health answers is left alone, a Running one whose /health doesn't
# fails the run (GitHub mails the failure), a Stopped or Failed one is started, a missing one is left to a deploy:
# "deploy=true" and "subscription=<id>" go to $GITHUB_OUTPUT (and stdout), so the workflow's next job runs deploy.yml
# in that subscription. Any other state
# (Pending, Creating: a deploy is under way) is left alone.
# In every other subscription that can still be changed (Enabled, Warned, PastDue), the group is deleted, so only one
# group ever costs and holds the DNS label. A subscription with no identity in AZURE_CLIENT_IDS, whose identity can't log in, or that is
# Disabled or Deleted is named and skipped. When an Azure for Students credit runs out its subscription turns Disabled,
# and the next run makes the next one active: that is the switch.
# Exit code 0 when the active subscription is fine or being fixed, 1 otherwise or with no active subscription.
# Tests: tools/ci/azure-keepalive.test.sh.
set -uo pipefail

here=$(cd "$(dirname "$0")" && pwd)
list=${1-}
resource_group=${2-}
container_group=${3:-fitlife}
output=${GITHUB_OUTPUT:-/dev/null}

if [ -z "${list//[ ,]/}" ]; then
  echo "::error::No subscription: set the repository variable AZURE_SUBSCRIPTION_IDS" >&2
  exit 1
fi
if [ -z "$resource_group" ]; then
  echo "::error::No resource group: set the repository variable AZURE_RESOURCE_GROUP" >&2
  exit 1
fi

# group_state: the group's state in the current subscription, "Missing" only on az's "not found" (#947)
group_state() {
  local show_error state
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
  echo "${state:-Unknown}"
}

# keep_up <subscription>: the active subscription's group is up, or being brought up
keep_up() {
  local id=$1 state fqdn
  az account set --subscription "$id" || return 1
  state=$(group_state) || return 1
  case $state in
    Running)
      fqdn=$(az container show --resource-group "$resource_group" --name "$container_group" \
        --query ipAddress.fqdn --output tsv) || return 1
      if curl --fail --silent --show-error --max-time 20 "https://$fqdn/health" >/dev/null; then
        echo "::notice title=azure-keepalive $id::up: https://$fqdn answers /health"
      else
        echo "::error title=azure-keepalive $id::the group is Running but https://$fqdn/health doesn't answer"
        return 1
      fi
      ;;
    Stopped | Failed | Succeeded)
      echo "::notice title=azure-keepalive $id::start: the group is $state"
      az container start --resource-group "$resource_group" --name "$container_group" || return 1
      ;;
    Missing)
      echo "::notice title=azure-keepalive $id::deploy: the group is missing here"
      printf 'deploy=true\nsubscription=%s\n' "$id" | tee -a "$output"
      ;;
    *) echo "::notice title=azure-keepalive $id::wait: the group is $state" ;;
  esac
}

# remove_group <subscription>: the group outside the active subscription is deleted, which also frees its DNS label
remove_group() {
  local id=$1 state
  az account set --subscription "$id" || return 1
  state=$(group_state) || return 1
  if [ "$state" = Missing ]; then
    echo "::notice title=azure-keepalive $id::skip: no group here"
  else
    az container delete --resource-group "$resource_group" --name "$container_group" --yes --output none || return 1
    echo "::notice title=azure-keepalive $id::deleted: the group ($state) runs only in the active subscription"
  fi
}

# used_up <subscription>: exit 0 when AZURE_CREDITS lists it and its spend is within the margin of the credit
used_up() {
  local id=$1 entry amount start spent pair
  entry=""
  IFS=, read -ra pairs <<<"${AZURE_CREDITS-}"
  for pair in "${pairs[@]}"; do
    pair=$(tr -d '[:space:]' <<<"$pair")
    [ "${pair%%=*}" = "$id" ] && entry=${pair#*=}
  done
  [ -n "$entry" ] || return 1
  amount=${entry%@*}
  start=${entry#*@}
  # Cost Management throttles often (429): up to 4 tries, AZURE_COST_RETRY_SECONDS (default 30) apart
  local try ok=0 cost_error
  cost_error=$(mktemp)
  for try in 1 2 3 4; do
    if spent=$(az rest --method post \
    --url "https://management.azure.com/subscriptions/$id/providers/Microsoft.CostManagement/query?api-version=2023-11-01" \
    --body "{\"type\":\"ActualCost\",\"timeframe\":\"Custom\",\"timePeriod\":{\"from\":\"${start}T00:00:00Z\",\"to\":\"$(date -u +%Y-%m-%dT%H:%M:%SZ)\"},\"dataset\":{\"granularity\":\"None\",\"aggregation\":{\"cost\":{\"name\":\"Cost\",\"function\":\"Sum\"}}}}" \
    --query "properties.rows[0][0]" --output tsv 2>"$cost_error"); then
      ok=1
      break
    fi
    [ "$try" -eq 4 ] || sleep "${AZURE_COST_RETRY_SECONDS:-30}"
  done
  if [ "$ok" -eq 0 ]; then
    echo "::warning title=azure-keepalive $id::the spend can't be read, so no switch: $(tr '\n' ' ' < "$cost_error")"
    rm -f "$cost_error"
    return 1
  fi
  rm -f "$cost_error"
  spent=${spent:-0}
  if awk -v s="$spent" -v a="$amount" -v m="${AZURE_CREDIT_MARGIN:-150}" 'BEGIN { exit !(s >= a - m) }'; then
    echo "::notice title=azure-keepalive $id::switch: spent $spent of the $amount credit since $start"
    return 0
  fi
  echo "::notice title=azure-keepalive $id::credit: spent $spent of $amount since $start"
  return 1
}

active=""
failed=0
IFS=, read -ra ids <<<"$list"
for id in "${ids[@]}"; do
  id=$(tr -d '[:space:]' <<<"$id")
  [ -n "$id" ] || continue
  login_error=$("$here/azure-login.sh" "$id" 2>&1 >/dev/null)
  case $? in
    0) ;;
    3) echo "::notice title=azure-keepalive $id::skip: no identity for this subscription in AZURE_CLIENT_IDS"; continue ;;
    *) echo "::warning title=azure-keepalive $id::skip: the identity can't log in: ${login_error//$'\n'/ }"; continue ;;
  esac
  accounts=$(az account list --all --query "[].[id,state]" --output tsv) || { failed=1; continue; }
  state=$(awk -F'\t' -v id="$id" '$1 == id { print $2; exit }' <<<"$accounts")
  if [ -z "$active" ] && [ "$state" = Enabled ] && ! used_up "$id"; then
    active=$id
    keep_up "$id" || { echo "::error title=azure-keepalive $id::keeping the group up failed"; failed=1; }
    continue
  fi
  case "$state" in
    Disabled | Deleted | '')
      echo "::notice title=azure-keepalive $id::skip: the subscription is ${state:-not visible to its identity}"
      ;;
    *)
      remove_group "$id" || { echo "::warning title=azure-keepalive $id::could not delete the group here"; }
      ;;
  esac
done

if [ -z "$active" ]; then
  echo "::error::No Enabled subscription in AZURE_SUBSCRIPTION_IDS whose identity logs in: FitLife can't run anywhere" >&2
  exit 1
fi
exit "$failed"
