#!/usr/bin/env bash
# Keeps FitLife up around the clock (azure-keepalive.yml) in exactly one subscription: the first Enabled one in
# AZURE_SUBSCRIPTION_IDS whose deploy identity logs in, the same one deploy.yml picks (tools/ci/azure-subscription.sh).
#   azure-keepalive.sh <AZURE_SUBSCRIPTION_IDS> <resource group> [container group, default fitlife]
# In that active subscription: a Running group whose /health answers is left alone, a Running one whose /health doesn't
# fails the run (GitHub mails the failure), a Stopped or Failed one is started, a missing one is left to a deploy:
# "deploy=true" goes to $GITHUB_OUTPUT (and stdout), so the workflow's next job runs deploy.yml. Any other state
# (Pending, Creating: a deploy is under way) is left alone.
# In every later subscription that can still run resources (Enabled, Warned, PastDue), a Running group is stopped, so
# only one group ever costs. A subscription with no identity in AZURE_CLIENT_IDS, whose identity can't log in, or that is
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
      echo "deploy=true" | tee -a "$output"
      ;;
    *) echo "::notice title=azure-keepalive $id::wait: the group is $state" ;;
  esac
}

# stop_other <subscription>: a group left Running outside the active subscription is stopped
stop_other() {
  local id=$1 state
  az account set --subscription "$id" || return 1
  state=$(group_state) || return 1
  if [ "$state" = Running ]; then
    az container stop --resource-group "$resource_group" --name "$container_group" || return 1
    echo "::notice title=azure-keepalive $id::stopped: only the active subscription runs the group"
  else
    echo "::notice title=azure-keepalive $id::skip: the group is $state, not Running"
  fi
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
  if [ -z "$active" ] && [ "$state" = Enabled ]; then
    active=$id
    keep_up "$id" || { echo "::error title=azure-keepalive $id::keeping the group up failed"; failed=1; }
    continue
  fi
  case "$state" in
    Disabled | Deleted | '')
      echo "::notice title=azure-keepalive $id::skip: the subscription is ${state:-not visible to its identity}"
      ;;
    *)
      stop_other "$id" || { echo "::warning title=azure-keepalive $id::could not stop the group here"; }
      ;;
  esac
done

if [ -z "$active" ]; then
  echo "::error::No Enabled subscription in AZURE_SUBSCRIPTION_IDS whose identity logs in: FitLife can't run anywhere" >&2
  exit 1
fi
exit "$failed"
