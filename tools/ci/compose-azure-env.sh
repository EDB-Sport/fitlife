#!/usr/bin/env bash
# compose-azure-env: every environment key a service has in deploy/compose/services.yml is in its container in
# deploy/azure/modules/containers.bicep too, or on the local-only list below (issue #524). So compose and Azure can't
# drift apart unnoticed (#519 was such a drift). Step 8 of tools/ci/deploy-check.sh.
# Usage: tools/ci/compose-azure-env.sh [services.yml containers.bicep main.bicepparam]   (default: the repo's files)
# Compared: the services that have a container in Azure. The gateway is Azure's "nginx" container. The services' containers
# come from the `for service in services` loop: one per entry of services in main.bicepparam, named
# containerNames[service.context] (#555; or '${service.context}-svc'), with the names in its concat(...): the shared lists
# and its own <var>[service.context] (serviceSettings). A service with no Azure container is named and skipped.
# Fails, naming the service and key, for a compose key the container lacks, and for a local-only entry that matches no
# compose key (so the list can't go stale). COMPOSE_AZURE_LOCAL_ONLY replaces the list (tests). Needs python3.
# Tests: tools/ci/compose-azure-env.test.sh
set -uo pipefail

# The local-only list: one entry per line, "<compose service or *>:<key or glob> <reason>".
# A real gap in Azure is listed here with its issue, so deploy-check stays green until that issue closes it.
LOCAL_ONLY='
identity-svc:Smtp__* #1097: the Nulstillingslink mail goes to the local Mailpit; Azure gets the SMTP settings of the provider (ADR 012) once its resource exists
identity-svc:PasswordReset__LinkPage #1097: set with the Smtp settings in Azure (ADR 012); in compose it points at the local gateway
membership-svc:PaymentProvider__ForwardMockResponseName #901: asks the WireMock stand-in for a declined charge; only the local stack has the mock
*:DevTools__Enabled the status page at / is local only (#713); tools/ci/devtools-guard.sh keeps it out of Azure
*:DOTNET_GCHeapHardLimit the GC heap cap is sized for the local 256m mem_limit (#1008); Azure sizes its own containers (dotnetContainer)
*:ASPNETCORE_ENVIRONMENT the services run in Development in compose so their Scalar pages answer (#717); Azure leaves it unset, so they run Production there
member-portal:DevTools__HealthUrls__* the addresses the local status page reads (#714); the page does not run in Azure
member-portal:DevTools__Links__* the two host addresses the local status page links to (#717); the page does not run in Azure
member-portal:DevTools__RabbitMq* the queues the local status page reads over the compose network (#715); the page does not run in Azure
member-portal:DevTools__FeatureStatusPath the path of the generated feature status file (#723); the page does not run in Azure
member-portal:DevTools__NewmanReportPath the path of the report the smoke collection writes (#724); the page does not run in Azure
member-portal:DevTools__Demo*Password the demo log-in buttons of the local status page (#718); tools/ci/devtools-guard.sh keeps them out of Azure
'

root=$(cd "$(dirname "$0")/../.." && pwd)
services=${1:-$root/deploy/compose/services.yml}
bicep=${2:-$root/deploy/azure/modules/containers.bicep}
bicepparam=${3:-$root/deploy/azure/main.bicepparam}
local_only=${COMPOSE_AZURE_LOCAL_ONLY-$LOCAL_ONLY}

for file in "$services" "$bicep" "$bicepparam"; do
  [ -f "$file" ] || {
    echo "FAIL no such file: $file"
    exit 1
  }
done

python3 - "$services" "$bicep" "$bicepparam" "$local_only" <<'PY'
import fnmatch, re, sys

services_file, bicep_file, bicepparam_file, local_only_text = sys.argv[1:5]
AZURE_NAME = {"gateway": "nginx"}

# The top-level extension mappings `x-<name>: &<anchor>` hold the blocks the services merge in with `<<` (#1076).
# anchor: name -> the keys of its mapping, one "  KEY: value" line each
lines = open(services_file, encoding="utf-8").read().splitlines()
anchors, anchor = {}, None
for line in lines:
    if m := re.match(r"^x-[A-Za-z0-9_-]+:\s*&([A-Za-z0-9_-]+)\s*$", line):
        anchor = m.group(1)
        anchors[anchor] = []
    elif anchor and (m := re.match(r"^  ([A-Za-z0-9_]+):", line)):
        anchors[anchor].append(m.group(1))
    elif re.match(r"^[^ #]", line):
        anchor = None

# compose: service -> its keys under environment:, literal or merged in from an anchor with `<<: *a` or `<<: [*a, *b]`
compose, service, in_env = {}, None, False
for line in lines:
    if m := re.match(r"^  ([A-Za-z0-9_-]+):\s*$", line):
        service, in_env = m.group(1), False
        compose[service] = []
    elif re.match(r"^    environment:\s*$", line):
        in_env = True
    elif re.match(r"^    \S", line):
        in_env = False
    elif in_env and service and (m := re.match(r"^      <<:\s*(.+)$", line)):
        for name in re.findall(r"\*([A-Za-z0-9_-]+)", m.group(1)):
            compose[service].extend(anchors.get(name, []))
    elif in_env and service and (m := re.match(r"^      ([A-Za-z0-9_]+):", line)):
        compose[service].append(m.group(1))

# main.bicepparam: the contexts of param services, in order
contexts, in_services = [], False
for line in open(bicepparam_file, encoding="utf-8"):
    if re.match(r"^param services = \[", line):
        in_services = True
    elif in_services and re.match(r"^\]", line):
        in_services = False
    elif in_services and (m := re.match(r"^\s*context: '([^']+)'", line)):
        contexts.append(m.group(1))

# bicep: container name -> the names in its environmentVariables, either a list or concat(lists, <var>[service.context]);
# and each `var <name> = {` object of lists (serviceSettings) -> key -> the names in that key's list, which may be a
# concat() of lists, one of them conditional (#762): its names count as the container's
azure, container, in_env, env_end, refs = {}, None, False, None, {}
objects, obj, obj_key, names = {}, None, None, {}
for line in open(bicep_file, encoding="utf-8"):
    if m := re.match(r"^var (\w+) = \{\s*$", line):
        obj, obj_key = m.group(1), None
        objects[obj] = {}
    elif obj and re.match(r"^\}", line):
        obj = None
    elif obj == "containerNames" and (m := re.match(r"^  (\w+): '([^']+)'", line)):
        names[m.group(1)] = m.group(2)
    elif m := re.match(r"^    name: containerNames\[service\.context\]", line):
        container, in_env = "${service.context}-svc", False
        azure[container], refs[container] = set(), []
    elif obj and (m := re.match(r"^  (\w+): (?:\[|concat\()", line)):
        obj_key = m.group(1)
        objects[obj][obj_key] = set()
    elif obj and obj_key and (m := re.match(r"^\s*name: '([A-Za-z0-9_]+)'", line)):
        objects[obj][obj_key].add(m.group(1))
    elif m := re.match(r"^    name: '([^']+)'", line):
        container, in_env = m.group(1), False
        azure[container], refs[container] = set(), []
    elif m := re.match(r"^(\s*)environmentVariables: (\[|concat\()", line):
        in_env, env_end = True, re.compile(r"^\s{%d}%s" % (len(m.group(1)), re.escape("]" if m.group(2) == "[" else ")")))
    elif in_env and env_end.match(line):
        in_env = False
    elif in_env and container and (m := re.match(r"^\s*name: '([A-Za-z0-9_]+)'", line)):
        azure[container].add(m.group(1))
    elif in_env and container and (m := re.match(r"^\s*(\w+)\[service\.context\]", line)):
        refs[container].append(m.group(1))

# the loop's container: one per context, with the shared names and the context's own
template = "${service.context}-svc"
if template in azure:
    for context in contexts:
        azure[names.get(context, f"{context}-svc")] = azure[template] | set().union(
            *(objects.get(var, {}).get(context, set()) for var in refs[template]))
    del azure[template]

entries = []
for line in local_only_text.splitlines():
    if line.strip():
        pattern, _, reason = line.strip().partition(" ")
        where, _, key = pattern.partition(":")
        entries.append((where, key, reason.strip(), pattern))
used = set()

failed = 0
for service, keys in compose.items():
    name = AZURE_NAME.get(service, service)
    if name not in azure:
        print(f"{service}: no container in Azure, skipped")
        continue
    print(f"{service} (Azure: {name}): {len(keys)} compose keys")
    for key in keys:
        if key in azure[name]:
            continue
        match = next((e for e in entries if e[0] in ("*", service) and fnmatch.fnmatchcase(key, e[1])), None)
        if match:
            used.add(match[3])
            print(f"  local only: {service} {key} ({match[2]})")
        else:
            failed += 1
            print(f"FAIL {service}: {key} is in compose but not in Azure's {name} container. "
                  "Do add it to deploy/azure/modules/containers.bicep, or to the local-only list in tools/ci/compose-azure-env.sh with a reason.")

for where, key, reason, pattern in entries:
    if pattern not in used and not any(
        AZURE_NAME.get(s, s) in azure and where in ("*", s) and any(fnmatch.fnmatchcase(k, key) and k not in azure[AZURE_NAME.get(s, s)] for k in ks)
        for s, ks in compose.items()
    ):
        failed += 1
        print(f"FAIL local-only entry {pattern} matches no compose key that Azure lacks. Do remove it from tools/ci/compose-azure-env.sh.")

if failed == 0:
    print("ok: every compose key of the services in Azure is in their containers or on the local-only list")
sys.exit(1 if failed else 0)
PY
