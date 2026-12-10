#!/usr/bin/env bash
# Acceptance check for #1008: every container in the compose stack has a memory ceiling, so no stack grows into
# the host's free RAM and stalls the machine when stacks overlap.
#
# Run it from anywhere in the repo:  deploy/compose/memory-limit.test.sh
# Needs nothing but the repo. It reads deploy/compose/*.yml; it starts nothing.
#
# Checks:
#   1. every service in compose.yaml, infrastructure.yml, services.yml and monitoring.yml has a mem_limit
#   2. the limits #1008 names: loki 256m, grafana 512m, vault 128m, mock-server 256m and rabbitmq 512m
#   3. rabbitmq's high-water mark is absolute (a number and a unit, not a fraction), below its 512m limit, and
#      comes from rabbitmq/rabbitmq.conf, mounted: the old RABBITMQ_VM_MEMORY_HIGH_WATERMARK variable is
#      deprecated and RabbitMQ 4 refuses to start with it
#   4. every .NET service in services.yml (one with a build:) has mem_limit: 256m and a DOTNET_GCHeapHardLimit
#      below it
set -euo pipefail

ROOT=$(git rev-parse --show-toplevel)
COMPOSE_DIR=$ROOT/deploy/compose

failures=0
fail() {
  failures=$((failures + 1))
  printf 'FAIL: %s\n' "$*" >&2
}
ok() { printf 'ok: %s\n' "$*"; }

# services <file>: the keys two spaces in under the top-level "services:" key; the next top-level key ends the block
services() {
  awk '/^[^[:space:]#]/ { in_services = /^services:/ }
       in_services && /^  [A-Za-z0-9_-]+:/ { sub(/:.*/, ""); print $1 }' "$1"
}

# service <file> <name>: the service's block, from its "  <name>:" line to the next service or top-level key, with
# the entries of each top-level anchor it merges in (<<: *anchor, #1076) written where its merge key is, so the value
# checks below see the service as compose does. A commented-out entry still does not count: the anchor pass skips
# commented lines, and `settings` filters the comments out of the block.
service() {
  awk -v name="  $2:" '
    # pass 1: the top-level extension mappings `x-<name>: &<anchor>` and their "  key: value" entries
    FNR == NR {
      if ($0 ~ /^x-[A-Za-z0-9_-]+: &[A-Za-z0-9_-]+/) {
        anchor = $0; sub(/^.*&/, "", anchor); sub(/[^A-Za-z0-9_-].*$/, "", anchor)
      } else if ($0 ~ /^[^[:space:]#]/) {
        anchor = ""
      } else if (anchor != "" && $0 ~ /^  [^[:space:]#]/) {
        entry[anchor, ++count[anchor]] = $0
      }
      next
    }
    # pass 2: the named service, each merge key replaced by its anchors entries at the merge keys indentation
    $0 == name { inside = 1; print; next }
    inside && /^  [a-z][a-z0-9-]*:$/ { exit }
    inside && /^[a-z]/ { exit }
    inside && /^    <<:[[:space:]]/ { merge("    "); next }
    inside && /^      <<:[[:space:]]/ { merge("      "); next }
    inside { print }
    function merge(prefix,   list, anchor, i, line) {
      list = $0
      sub(/^[^:]*:[[:space:]]*/, "", list)
      while (match(list, /\*[A-Za-z0-9_-]+/)) {
        anchor = substr(list, RSTART + 1, RLENGTH - 1)
        list = substr(list, RSTART + RLENGTH)
        for (i = 1; i <= count[anchor]; i++) {
          line = entry[anchor, i]
          sub(/^  /, prefix, line)
          print line
        }
      }
    }' "$1" "$1"
}

# settings <block>: the block's lines that configure it; a commented-out setting must not pass
settings() { grep -v '^ *#' <<<"$1" || true; }

# mem_limit <block>: the service's mem_limit value, empty when it has none
mem_limit() {
  settings "$1" | sed -nE 's/^    mem_limit:[[:space:]]*([^[:space:]#]+).*$/\1/p' | head -1
}

# env_value <block> <key>: the value of one of the service's environment keys, empty when it has none
env_value() {
  settings "$1" | sed -nE "s/^      $2:[[:space:]]*([^[:space:]#]+).*$/\\1/p" | head -1
}

# bytes <size>: a size as a number of bytes. Compose's binary suffixes (256m), RabbitMQ's (300MiB) and a hex
# .NET value (0xC000000) all work; anything else, or a fraction such as RabbitMQ's 0.4, fails.
bytes() {
  local value number unit
  value=$(printf '%s' "$1" | tr '[:upper:]' '[:lower:]')
  if [[ $value =~ ^0x[0-9a-f]+$ ]]; then
    printf '%d\n' "$((value))"
    return 0
  fi
  if [[ $value =~ ^([0-9]+)(b|k|kb|kib|m|mb|mib|g|gb|gib)?$ ]]; then
    number=${BASH_REMATCH[1]} unit=${BASH_REMATCH[2]:-b}
    case $unit in
      b) ;;
      k | kb | kib) number=$((number * 1024)) ;;
      m | mb | mib) number=$((number * 1024 * 1024)) ;;
      g | gb | gib) number=$((number * 1024 * 1024 * 1024)) ;;
    esac
    printf '%s\n' "$number"
    return 0
  fi
  return 1
}

# 1. Every service in every file has a mem_limit, so a new container cannot land without one.
for file in compose.yaml infrastructure.yml services.yml monitoring.yml; do
  while IFS= read -r name; do
    limit=$(mem_limit "$(service "$COMPOSE_DIR/$file" "$name")")
    if [[ -n $limit ]]; then
      ok "$file: $name has mem_limit: $limit"
    else
      fail "$file: $name has no mem_limit"
    fi
  done < <(services "$COMPOSE_DIR/$file")
done

# 2. The values #1008 names, spelled as the issue gives them.
while IFS=: read -r file name wanted; do
  limit=$(mem_limit "$(service "$COMPOSE_DIR/$file" "$name")")
  if [[ $limit == "$wanted" ]]; then
    ok "$file: $name has mem_limit: $wanted"
  else
    fail "$file: $name has mem_limit '${limit:-<none>}', wanted '$wanted'"
  fi
done <<'EOF'
monitoring.yml:loki:256m
monitoring.yml:grafana:512m
infrastructure.yml:vault:128m
infrastructure.yml:mock-server:256m
infrastructure.yml:rabbitmq:512m
EOF

# 3. RabbitMQ's high-water mark is absolute and leaves room under its 512m limit. The default is a fraction
# of the RAM the container sees, which is not the same as the limit. It is a setting in rabbitmq.conf:
# RabbitMQ 4 refuses the old RABBITMQ_VM_MEMORY_HIGH_WATERMARK environment variable at start-up.
rabbitmq=$(service "$COMPOSE_DIR/infrastructure.yml" rabbitmq)
limit=$(mem_limit "$rabbitmq")
conf=$COMPOSE_DIR/rabbitmq/rabbitmq.conf
watermark=""
if [[ -f $conf ]]; then
  ok "rabbitmq/rabbitmq.conf exists"
  watermark=$(grep -v '^ *#' "$conf" |
    sed -nE 's/^[[:space:]]*vm_memory_high_watermark\.absolute[[:space:]]*=[[:space:]]*([^[:space:]#]+).*$/\1/p' | head -1)
else
  fail "rabbitmq/rabbitmq.conf does not exist, so the high-water mark is a fraction of the RAM it sees"
fi
if grep -qF 'RABBITMQ_VM_MEMORY_HIGH_WATERMARK' <<<"$(settings "$rabbitmq")"; then
  fail "rabbitmq sets RABBITMQ_VM_MEMORY_HIGH_WATERMARK, which RabbitMQ 4 refuses as deprecated: the container does not start"
fi
if grep -qF './rabbitmq/rabbitmq.conf:/etc/rabbitmq/rabbitmq.conf:ro' <<<"$(settings "$rabbitmq")"; then
  ok "rabbitmq.conf is mounted at the image's own config path"
else
  fail "rabbitmq does not mount rabbitmq/rabbitmq.conf at /etc/rabbitmq/rabbitmq.conf, so the file is not read"
fi
if [[ -z $watermark ]]; then
  fail "rabbitmq/rabbitmq.conf sets no absolute vm_memory_high_watermark, so the default fraction of the RAM applies"
elif ! watermark_bytes=$(bytes "$watermark"); then
  fail "rabbitmq's vm_memory_high_watermark.absolute '$watermark' is not an absolute size (e.g. 300MiB)"
elif [[ -z $limit ]] || ! limit_bytes=$(bytes "$limit"); then
  fail "rabbitmq's mem_limit '${limit:-<none>}' is not a size: cannot tell whether the watermark fits"
elif ((watermark_bytes >= limit_bytes)); then
  fail "rabbitmq's vm_memory_high_watermark.absolute $watermark ($watermark_bytes bytes) is not below its mem_limit $limit ($limit_bytes bytes)"
else
  ok "rabbitmq's vm_memory_high_watermark.absolute $watermark is absolute and below its mem_limit $limit"
fi

# 4. Every .NET service carries both settings, with the GC heap under the container limit.
while IFS= read -r name; do
  block=$(service "$COMPOSE_DIR/services.yml" "$name")
  if ! grep -qE '^    build:' <<<"$block"; then continue; fi

  limit=$(mem_limit "$block")
  if [[ $limit == 256m ]]; then
    ok "services.yml: $name has mem_limit: 256m"
  else
    fail "services.yml: $name has mem_limit '${limit:-<none>}', wanted '256m'"
  fi

  gc=$(env_value "$block" DOTNET_GCHeapHardLimit)
  if [[ -z $gc ]]; then
    fail "services.yml: $name sets no DOTNET_GCHeapHardLimit, so its GC can grow into the container's whole limit"
  elif ! gc_bytes=$(bytes "$gc"); then
    fail "services.yml: $name's DOTNET_GCHeapHardLimit '$gc' is not a hex byte count (e.g. 0xC000000)"
  elif [[ -z $limit ]] || ! limit_bytes=$(bytes "$limit"); then
    fail "services.yml: $name's mem_limit '${limit:-<none>}' is not a size: cannot tell whether the GC limit fits"
  elif ((gc_bytes >= limit_bytes)); then
    fail "services.yml: $name's DOTNET_GCHeapHardLimit $gc ($gc_bytes bytes) is not below its mem_limit $limit ($limit_bytes bytes)"
  else
    ok "services.yml: $name's DOTNET_GCHeapHardLimit $gc is below its mem_limit $limit"
  fi
done < <(services "$COMPOSE_DIR/services.yml")

if ((failures > 0)); then
  printf '%d check(s) failed\n' "$failures" >&2
  exit 1
fi
echo "all memory-limit checks passed"
