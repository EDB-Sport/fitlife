#!/bin/sh
# Writes the stack's secrets into Vault (#17, course rule #9). vault/start.sh runs it each time the
# Vault container starts, because dev-mode Vault keeps everything in memory and starts empty.
#
# Each service gets one secret, secret/<name>-svc, for every name in SERVICE_DATABASES (e.g. booking-svc).
# The keys are configuration keys, so a service can load the secret into IConfiguration as it is:
#   MongoDb:Password    from <NAME>_DB_PASSWORD, for the service's own database user
#   RabbitMq:Username   from RABBITMQ_USERNAME
#   RabbitMq:Password   from RABBITMQ_PASSWORD
#   Jwt:SigningKey      from JWT_SIGNING_KEY
# and identity-svc also gets, when SMTP_PASSWORD is set (Azure, #1285; compose mails Mailpit with no log-in):
#   Smtp:Password       from SMTP_PASSWORD, the app password of the group's Gmail account (ADR 012)
# VAULT_ADDR and VAULT_TOKEN tell the vault CLI where to write. `kv put` replaces the secret, so running
# the script again is safe.
set -eu

require() {
  eval "value=\${$1:-}"
  if [ -z "$value" ]; then
    echo "seed: $1 is not set" >&2
    exit 1
  fi
}

for variable in VAULT_ADDR VAULT_TOKEN SERVICE_DATABASES RABBITMQ_USERNAME RABBITMQ_PASSWORD JWT_SIGNING_KEY; do
  require "$variable"
done

for service in $SERVICE_DATABASES; do
  password_variable="$(echo "$service" | tr '[:lower:]' '[:upper:]')_DB_PASSWORD"
  require "$password_variable"
  db_password="$(printenv "$password_variable")"

  set -- "MongoDb:Password=$db_password" \
    "RabbitMq:Username=$RABBITMQ_USERNAME" \
    "RabbitMq:Password=$RABBITMQ_PASSWORD" \
    "Jwt:SigningKey=$JWT_SIGNING_KEY"
  if [ "$service" = identity ] && [ -n "${SMTP_PASSWORD:-}" ]; then
    set -- "$@" "Smtp:Password=$SMTP_PASSWORD"
  fi

  vault kv put -mount=secret "$service-svc" "$@" >/dev/null
  echo "seed: wrote secret/$service-svc"
done
