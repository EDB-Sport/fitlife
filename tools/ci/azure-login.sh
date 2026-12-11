#!/usr/bin/env bash
# Logs in to one Azure subscription with that subscription's own identity (issue #1387), so a subscription that is
# Warned, Disabled or gone (and the identities in it) can't break the log-in to the others.
#   azure-login.sh <subscription id>
# The identity is the client id that the environment variable AZURE_CLIENT_IDS maps to the subscription
# (`<subscription id>=<client id>`, comma-separated; the `production` environment holds the deploy identities, the
# `azure-sweep` environment the sweep ones). It asks GitHub for an OpenID Connect token (the job needs
# `id-token: write`) and logs in with `az login --service-principal --federated-token`, as azure/login does.
# Needs AZURE_TENANT_ID. Exit code 0 when logged in, 3 when the subscription has no identity in AZURE_CLIENT_IDS,
# 1 when the token or the log-in fails. Tests: tools/ci/azure-login.test.sh.
set -uo pipefail

subscription=${1-}
client=""
IFS=, read -ra pairs <<<"${AZURE_CLIENT_IDS-}"
for pair in "${pairs[@]}"; do
  pair=$(tr -d '[:space:]' <<<"$pair")
  if [ "${pair%%=*}" = "$subscription" ]; then
    client=${pair#*=}
    break
  fi
done
if [ -z "$subscription" ] || [ -z "$client" ]; then
  echo "no identity for $subscription in AZURE_CLIENT_IDS" >&2
  exit 3
fi
if [ -z "${AZURE_TENANT_ID-}" ]; then
  echo "::error::No tenant to log in to: set the environment secret AZURE_TENANT_ID" >&2
  exit 1
fi
if [ -z "${ACTIONS_ID_TOKEN_REQUEST_URL-}" ] || [ -z "${ACTIONS_ID_TOKEN_REQUEST_TOKEN-}" ]; then
  echo "::error::No OpenID Connect token from GitHub: the job needs the permission id-token: write" >&2
  exit 1
fi

answer=$(curl --silent --show-error --fail \
  --header "Authorization: bearer $ACTIONS_ID_TOKEN_REQUEST_TOKEN" \
  "$ACTIONS_ID_TOKEN_REQUEST_URL&audience=api://AzureADTokenExchange") || exit 1
token=$(sed -n 's/.*"value":"\([^"]*\)".*/\1/p' <<<"$answer")
[ -n "$token" ] || { echo "::error::GitHub's OpenID Connect answer had no token" >&2; exit 1; }

az login --service-principal --username "$client" --tenant "$AZURE_TENANT_ID" --federated-token "$token" \
  --allow-no-subscriptions --output none || exit 1
