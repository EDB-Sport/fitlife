#!/usr/bin/env bash
# Acceptance check for #23, #277, #371, #386, #554, #555, #650 and #1341: the production topology on Azure Container Instances, checked offline.
# It compiles deploy/azure/main.bicep to ARM JSON, works out the container group the way Azure would (for the
# values main.bicepparam gives), and checks it. It needs no Azure login and creates nothing.
#
# Run it from anywhere in the repo:  deploy/azure/topology.test.sh
# Needs bash, git, python3 and the Bicep CLI (`az bicep install`, or BICEP=<path to bicep>).
#
# Checks:
#   1. the group holds Nginx, MongoDB, RabbitMQ and Vault and no Caddy, and only Nginx has a public port (443). Nginx's
#      command renders the templates and loads the ACME module (ADR 013), word for word as deploy/azure/acme-check runs it
#   2. restartPolicy Always, and a liveness and a readiness probe on every container
#   3. the CPU and memory requests fit the container-group limit (LIMIT_CPU, LIMIT_MEMORY_GB below),
#      and memory is in 0.1 GB steps, the only amounts ACI accepts
#   4. every secret is a secure parameter and reaches containers as secureValue, never as value
#   5. Nginx (its ACME state, at acme.conf.template's state_path), Loki and Grafana keep their data on Azure Files shares. MongoDB keeps /data/db on an emptyDir in the
#      group (#650), so the storage account has no mongodb-data share, and MongoDB, RabbitMQ and Vault mount no share
#   6. MongoDB's init script and Vault's start and seed scripts are the compose files, so there is one source
#   7. every service reads its secret from Vault in the group (#17): its address on localhost, the token as
#      a secureValue. The member portal and the MCP server read no secret, so they have no Vault settings (#555)
#   8. the member portal is in the group only when main.bicepparam gets a UI version (UI_IMAGE_TAG), because
#      until the portal has a release there is no image to pull (#198)
#   9. NotificationService (#261): notification-svc gets Loki__Url on the group's localhost, and its database password
#      is a secure parameter
#  10. NotificationService is one more entry of the services in main.bicepparam (#554), on port 5004, at the version
#      NOTIFICATION_IMAGE_TAG gives, with no switch of its own (includeNotificationService is gone)
#  11. Booking, Membership, Identity, NotificationService, TrainingService and the MCP server are in the group (#371,
#      #554, #555, #1341), each on its own port (the one Nginx routes to), with ASPNETCORE_HTTP_PORTS
#  12. each of the six gets the settings its block in deploy/compose/services.yml has, with 127.0.0.1 addresses
#      and its secrets as secureValue, and nothing else (only PaymentProvider__ForwardMockResponseName, #901,
#      ASPNETCORE_ENVIRONMENT, #717, and DOTNET_GCHeapHardLimit, #1008, are left out). Loki__Url is Loki in the
#      group (#277), and PaymentProvider__BaseUrl
#      is the mock outside it (check 20). Only the group has PaymentProvider__MockResponseName (#762)
#  13. the Nginx container has a value for every ${...} in the template
#  14. the demo accounts' passwords reach Identity from their own secrets, and no password of .env.example is in
#      deploy/azure
#  15. Booking seeds the demo class schedule (#386): booking-svc has the seed setting at "true", under the one key
#      src/BookingService/Program.cs reads, and compose's booking-svc block has the same key
#  16. the member portal reaches the gateway (#599): member-portal has the gateway address under the key
#      src/MemberPortal.Web reads, on the group's localhost and Nginx's port, and compose's member-portal sets the same key
#  17. the HTTP probes (#697): readiness is /health. Liveness, which restarts the container, is /health/live for a
#      service that maps it, so a RabbitMQ outage doesn't restart it, and /health for the other services, Nginx and
#      the member portal. Which service maps /health/live comes from its code in src/; one that reads from RabbitMQ
#      (registers an event consumer) must map it, and Membership maps it for its pending events job (#1032)
#  18. the MCP server (#555) is one more entry of the services in main.bicepparam, as mcp-server, at the version
#      MCP_IMAGE_TAG gives, and gets Loki__Url on the group's localhost
#  19. Loki and Grafana (#277): a loki and a grafana container, each on its own port with HTTP probes (Loki's /ready,
#      Grafana's /grafana/api/health), their data on Azure Files shares (check 5), Loki's config and every file of
#      deploy/compose/grafana/provisioning/ mounted byte for byte from the compose files (not a copy), Grafana with the
#      settings of its block in deploy/compose/monitoring.yml (Loki and the public /grafana/ address in the group),
#      GRAFANA_ADMIN_PASSWORD from the @secure() parameter grafanaAdminPassword, Nginx's GRAFANA_URL and the member
#      portal's Loki__Url on the two containers' ports
#  20. the payment provider (#762): its mock's address comes from PAYMENT_PROVIDER_MOCK_URL, never from a file, and
#      membership-svc gets it as PaymentProvider__BaseUrl with MonthlyCharge__Enabled, and
#      PaymentProvider__MockResponseName charge-approved, as that mock declines a charge that names no example. Without
#      an address (unset, or empty as deploy.yml gives an unset repository variable) it gets none of the three, so
#      nothing is charged
#  21. TrainingService (#1341) is one more entry of the services in main.bicepparam, as training-svc on port 5006 (Nginx's
#      TRAINING_URL), at the version TRAINING_IMAGE_TAG gives. Its database password is a secure parameter that MongoDB
#      and Vault get, and their SERVICE_DATABASES is compose's, so the init script and the seed cover every service
#  22. Glemt adgangskode (#1285, ADR 012): identity-svc sends through Gmail SMTP (smtp.gmail.com, 587, StartTls), logs
#      in and sends as SMTP_USERNAME, and its Nulstillingslink opens the portal on the public address. The app password
#      is the @secure() parameter smtpPassword, which only Vault gets (as SMTP_PASSWORD, for its seed script)
#  23. the ACME directory (ADR 013): Let's Encrypt production when ACME_DIRECTORY_URL is unset or empty (GitHub
#      passes an unset repository variable as ''), and the directory it names when set, e.g. Let's Encrypt staging
set -euo pipefail

# The limit per container group for Linux containers without GPU in most regions, switzerlandnorth included
# (Microsoft Learn: "Resource availability and quota limits for ACI", standard SKU).
LIMIT_CPU=4
LIMIT_MEMORY_GB=16

ROOT=$(git rev-parse --show-toplevel)
cd "$ROOT"

WORK=$(mktemp -d "${TMPDIR:-/tmp}/topology-test.XXXXXX")
trap 'rm -rf "$WORK"' EXIT

if [[ -n ${BICEP:-} ]]; then
  "$BICEP" build deploy/azure/main.bicep --stdout >"$WORK/main.json"
else
  az bicep build --file deploy/azure/main.bicep --stdout >"$WORK/main.json"
fi

# main.bicepparam as deploy.yml compiles it, with the versions $1 (UI_IMAGE_TAG), $2 (NOTIFICATION_IMAGE_TAG),
# $3 (MCP_IMAGE_TAG) and $4 (TRAINING_IMAGE_TAG), each left unset when empty, and $5 as PAYMENT_PROVIDER_MOCK_URL and $6
# as ACME_DIRECTORY_URL, each left unset when not given. Made-up secrets, as the file reads them from the environment and doesn't compile without them.
# NotificationService's and TrainingService's database passwords, the three demo passwords and Grafana's admin password
# differ from the rest, so checks 9, 14, 19 and 21 can tell which secret reaches which setting.
build_params() {
  (
    for name in DOCKERHUB_USERNAME DOCKERHUB_PULL_TOKEN MONGO_ROOT_PASSWORD BOOKING_DB_PASSWORD \
      MEMBERSHIP_DB_PASSWORD IDENTITY_DB_PASSWORD RABBITMQ_PASSWORD VAULT_DEV_ROOT_TOKEN; do
      export "$name=made-up"
    done
    export JWT_SIGNING_KEY=made-up-signing-key-of-32-characters
    export NOTIFICATION_DB_PASSWORD=made-up-notification-db
    export TRAINING_DB_PASSWORD=made-up-training-db
    export DEMO_MEDLEM_PASSWORD=made-up-demo-medlem DEMO_TRAENER_PASSWORD=made-up-demo-traener DEMO_ADMIN_PASSWORD=made-up-demo-admin
    export GRAFANA_ADMIN_PASSWORD=made-up-grafana-admin
    export SMTP_USERNAME=made-up-sender@example.com SMTP_PASSWORD=made-up-smtp-app-password
    unset UI_IMAGE_TAG NOTIFICATION_IMAGE_TAG MCP_IMAGE_TAG TRAINING_IMAGE_TAG PAYMENT_PROVIDER_MOCK_URL ACME_DIRECTORY_URL
    if [[ $# -ge 5 ]]; then export PAYMENT_PROVIDER_MOCK_URL=$5; fi
    if [[ $# -ge 6 ]]; then export ACME_DIRECTORY_URL=$6; fi
    if [[ -n $1 ]]; then export UI_IMAGE_TAG=$1; fi
    if [[ -n $2 ]]; then export NOTIFICATION_IMAGE_TAG=$2; fi
    if [[ -n $3 ]]; then export MCP_IMAGE_TAG=$3; fi
    if [[ -n $4 ]]; then export TRAINING_IMAGE_TAG=$4; fi
    if [[ -n ${BICEP:-} ]]; then
      "$BICEP" build-params deploy/azure/main.bicepparam --stdout
    else
      az bicep build-params --file deploy/azure/main.bicepparam --stdout
    fi
  )
}
build_params "" "" "" "" >"$WORK/params-without-versions.json"
build_params 1.2.3 4.5.6 7.8.9 6.7.8 https://made-up.mock.pstmn.io \
  https://acme-staging-v02.api.letsencrypt.org/directory >"$WORK/params-with-versions.json"
build_params "" "" "" "" "" "" >"$WORK/params-with-empty-mock-url.json"

LIMIT_CPU=$LIMIT_CPU LIMIT_MEMORY_GB=$LIMIT_MEMORY_GB python3 -I - "$WORK/main.json" "$ROOT" \
  "$WORK/params-without-versions.json" "$WORK/params-with-versions.json" "$WORK/params-with-empty-mock-url.json" <<'PY'
import base64, glob, json, os, re, sys

template_path, root, params_without_path, params_with_path, params_empty_mock_path = sys.argv[1:6]
main = json.load(open(template_path))
failures = []

def ok(message): print(f"ok: {message}")
def fail(message):
    failures.append(message)
    print(f"FAIL: {message}", file=sys.stderr)

# ---- Working out the container group --------------------------------------------------------------------
# The group's containers are an ARM expression over the parameters (a loop over the services, and a filter for the
# member portal). This evaluates the few functions the compiled template uses, so the checks below see the containers
# Azure would create for the values main.bicepparam gives.

def tokenize(text):
    tokens, i = [], 0
    while i < len(text):
        c = text[i]
        if c.isspace():
            i += 1
        elif c == "'":
            j, out = i + 1, ""
            while True:
                if text[j] == "'":
                    if text[j + 1:j + 2] == "'":
                        out += "'"
                        j += 2
                        continue
                    break
                out += text[j]
                j += 1
            tokens.append(("lit", out))
            i = j + 1
        elif c.isdigit() or (c == "-" and text[i + 1:i + 2].isdigit()):
            number = re.compile(r"-?\d+(\.\d+)?").match(text, i)
            tokens.append(("lit", float(number.group()) if number.group(1) else int(number.group())))
            i = number.end()
        elif c.isalpha() or c == "_":
            name = re.compile(r"[A-Za-z_]\w*(?:\.[A-Za-z_]\w*(?=\())?").match(text, i)
            tokens.append(("id", name.group()))
            i = name.end()
        else:
            tokens.append(("p", c))
            i += 1
    return tokens

def parse_primary(tokens, pos):
    kind, value = tokens[pos]
    if kind == "lit":
        return ("lit", value), pos + 1
    if tokens[pos + 1:pos + 2] == [("p", "(")]:
        args, pos = [], pos + 2
        while tokens[pos] != ("p", ")"):
            arg, pos = parse_expression(tokens, pos)
            args.append(arg)
            if tokens[pos] == ("p", ","):
                pos += 1
        return ("call", value, args), pos + 1
    return ("lit", {"true": True, "false": False, "null": None}[value]), pos + 1

def parse_expression(tokens, pos):
    node, pos = parse_primary(tokens, pos)
    while pos < len(tokens) and tokens[pos] in (("p", "."), ("p", "[")):
        if tokens[pos] == ("p", "."):
            node, pos = ("prop", node, ("lit", tokens[pos + 1][1])), pos + 2
        else:
            index, pos = parse_expression(tokens, pos + 1)
            node, pos = ("prop", node, index), pos + 1  # past the closing ]
    return node, pos

class Thunk:
    """A module parameter: the expression in the calling template, worked out when the module asks for it."""
    def __init__(self, work):
        self.work = work

class Scope:
    """One template with its parameters: the main template, a module, or a user-defined function."""
    def __init__(self, template, params):
        self.template, self.params = template, params
        self.known_params, self.known_variables, self.lambdas, self.copies = {}, {}, {}, {}

    def param(self, name):
        if name not in self.known_params:
            if name not in self.params:
                self.known_params[name] = self.resolve(self.template["parameters"][name]["defaultValue"])
            elif isinstance(self.params[name], Thunk):
                self.known_params[name] = self.params[name].work()
            else:
                self.known_params[name] = self.params[name]
        return self.known_params[name]

    def variable(self, name):
        if name not in self.known_variables:
            variables = self.template["variables"]
            copy = next((c for c in variables.get("copy", []) if c["name"] == name), None)
            if copy:
                items = []
                for index in range(self.resolve(copy["count"])):
                    self.copies[name] = index
                    items.append(self.resolve(copy["input"]))
                self.known_variables[name] = items
            else:
                self.known_variables[name] = self.resolve(variables[name])
        return self.known_variables[name]

    def resolve(self, value):
        if isinstance(value, str):
            if value.startswith("[") and value.endswith("]") and not value.startswith("[["):
                node, _ = parse_expression(tokenize(value[1:-1]), 0)
                return self.evaluate(node)
            return value
        if isinstance(value, dict):
            return {key: self.resolve(item) for key, item in value.items()}
        if isinstance(value, list):
            return [self.resolve(item) for item in value]
        return value

    def evaluate(self, node):
        if node[0] == "lit":
            return node[1]
        if node[0] == "prop":
            return self.evaluate(node[1])[self.evaluate(node[2])]
        _, name, args = node
        if name == "lambda":
            names, body = [a[1] for a in args[:-1]], args[-1]
            def call(*items):
                saved = {n: self.lambdas.get(n) for n in names}
                self.lambdas.update(zip(names, items))
                try:
                    return self.evaluate(body)
                finally:
                    self.lambdas.update(saved)
            return call
        values = [self.evaluate(a) for a in args]
        if name == "parameters": return self.param(values[0])
        if name == "variables": return self.variable(values[0])
        if name == "lambdaVariables": return self.lambdas[values[0]]
        if name == "copyIndex": return self.copies[values[0]]
        if name == "format": return values[0].format(*[str(v) for v in values[1:]])
        if name == "string": return str(values[0])
        if name == "concat": return [x for v in values for x in v] if isinstance(values[0], list) else "".join(str(v) for v in values)
        if name == "createObject": return dict(zip(values[0::2], values[1::2]))
        if name == "createArray": return list(values)
        if name == "json": return json.loads(values[0])
        if name == "empty": return not values[0]
        if name == "length": return len(values[0])
        if name == "map": return [values[1](x) for x in values[0]]
        if name == "filter": return [x for x in values[0] if values[1](x)]
        if name == "equals": return values[0] == values[1]
        if name == "contains": return values[1] in values[0]
        if name == "or": return any(values)
        if name == "and": return all(values)
        if name == "not": return not values[0]
        if name == "if": return values[1] if values[0] else values[2]
        if "." in name:  # a user-defined function, e.g. __bicep.healthProbe
            namespace, member = name.split(".")
            for functions in self.template.get("functions", []):
                if functions["namespace"] == namespace:
                    definition = functions["members"][member]
                    scope = Scope(self.template, {p["name"]: v for p, v in zip(definition["parameters"], values)})
                    return scope.resolve(definition["output"]["value"])
        raise ValueError(f"this check can't work out {name}() in the template")

def find_group(scope):
    """The scope of the template that declares the container group, and the group itself."""
    resources = scope.template.get("resources", [])
    # languageVersion 2.0 templates name their resources: an object instead of a list.
    for resource in resources.values() if isinstance(resources, dict) else resources:
        if resource.get("type") == "Microsoft.ContainerInstance/containerGroups":
            return scope, resource
        nested = resource.get("properties", {}).get("template")
        if nested:
            given = {name: Thunk(lambda expression=parameter["value"]: scope.resolve(expression))
                     for name, parameter in resource["properties"].get("parameters", {}).items()}
            found = find_group(Scope(nested, given))
            if found:
                return found
    return None

def bicepparam(path):
    return {name: p.get("value") for name, p in json.loads(json.load(open(path))["parametersJson"])["parameters"].items()}

def group_for(params_path):
    found = find_group(Scope(main, bicepparam(params_path)))
    if not found:
        print("FAIL: no container group in main.bicep", file=sys.stderr)
        sys.exit(1)
    return found

scope, group = group_for(params_with_path)
properties = group["properties"]
template, variables = scope.template, scope.template.get("variables", {})
# The containers Azure creates for a set of values, by name.
def containers_for(params_path):
    values_scope, values_group = group_for(params_path)
    return {c["name"]: c["properties"] for c in values_scope.resolve(values_group["properties"]["containers"])}
# With both versions: every container the group can hold.
containers = {c["name"]: c["properties"] for c in scope.resolve(properties["containers"])}

# Resolve the simple expressions the volumes use: [variables('x')], [json('0.25')], numbers.
def resolve(value):
    if isinstance(value, str):
        match = re.fullmatch(r"\[variables\('([^']+)'\)\]", value)
        if match:
            return resolve(variables[match.group(1)])
        match = re.fullmatch(r"\[json\('([^']+)'\)\]", value)
        if match:
            return json.loads(match.group(1))
        return value
    if isinstance(value, dict):
        return {key: resolve(item) for key, item in value.items()}
    if isinstance(value, list):
        return [resolve(item) for item in value]
    return value

def environment(container_name):
    return {v["name"]: v for v in containers.get(container_name, {}).get("environmentVariables", [])}

# 1. Containers and the one public port.
for name in ["nginx", "mongodb", "rabbitmq", "vault", "loki", "grafana"]:
    if name in containers:
        ok(f"container {name}")
    else:
        fail(f"no container {name} in the group")
if "caddy" in containers:
    fail("the group still has a caddy container: Nginx terminates TLS itself (ADR 013)")
else:
    ok("no caddy container")
public_ports = [p["port"] for p in properties.get("ipAddress", {}).get("ports", [])]
if public_ports == [443]:
    ok("only 443 is public")
else:
    fail(f"public ports are {public_ports}, expected only 443")
holds_443 = sorted(name for name, container in containers.items() if any(p.get("port") == 443 for p in container.get("ports", [])))
if holds_443 == ["nginx"]:
    ok("nginx holds 443")
else:
    fail(f"443 should be nginx's alone, but is held by {holds_443}")
# ACI's command replaces the image's entrypoint: it has to call /docker-entrypoint.sh (the templates) and load the module.
nginx_command = ["/docker-entrypoint.sh", "nginx", "-g", "daemon off; load_module modules/ngx_http_acme_module.so;"]
if (containers.get("nginx") or {}).get("command") == nginx_command:
    ok("nginx's command renders the templates and loads the ACME module")
else:
    fail(f"nginx's command is {(containers.get('nginx') or {}).get('command')}, expected {nginx_command}")
with open(os.path.join(root, "deploy/azure/acme-check/compose.yaml"), encoding="utf-8") as check_file:
    check_entrypoint = re.search(r"^    entrypoint: (\[.*\])", check_file.read(), re.M)
if check_entrypoint and json.loads(check_entrypoint.group(1)) == nginx_command:
    ok("deploy/azure/acme-check runs the gateway with the same command")
else:
    fail("deploy/azure/acme-check/compose.yaml's gateway entrypoint differs from nginx's command in containers.bicep")

# 2. Restart policy and probes.
if properties.get("restartPolicy") == "Always":
    ok("restartPolicy Always")
else:
    fail(f"restartPolicy is {properties.get('restartPolicy')}, expected Always")
for name, container in containers.items():
    missing = [probe for probe in ("livenessProbe", "readinessProbe") if not container.get(probe)]
    if missing:
        fail(f"{name} has no {' and no '.join(missing)}")
if all(c.get("livenessProbe") and c.get("readinessProbe") for c in containers.values()):
    ok("every container has a liveness and a readiness probe")

# 3. Requests against the group limit.
cpu = memory = 0.0
for name, container in containers.items():
    requests = resolve(container["resources"])["requests"]
    cpu += float(requests["cpu"])
    memory += float(requests["memoryInGB"])
limit_cpu, limit_memory = float(os.environ["LIMIT_CPU"]), float(os.environ["LIMIT_MEMORY_GB"])
summary = f"{len(containers)} containers request {cpu:g} vCPU and {memory:g} GB (limit {limit_cpu:g} vCPU, {limit_memory:g} GB)"
if cpu <= limit_cpu and memory <= limit_memory:
    ok(summary)
else:
    fail(summary)
# ACI accepts memory only in 0.1 GB steps and refuses the deploy otherwise (MemoryRequirementNotTimesOfOneTenthGB, #179)
off_step = []
for name, container in containers.items():
    gb = float(resolve(container["resources"])["requests"]["memoryInGB"])
    if abs(gb * 10 - round(gb * 10)) > 1e-6:
        off_step.append(f"{name} ({gb:g} GB)")
if off_step:
    fail(f"memory not in 0.1 GB steps: {', '.join(off_step)}")
else:
    ok("every memory request is in 0.1 GB steps")

# 4. Secrets: secure parameters, passed as secureValue.
secret_name = re.compile(r"(PASS|TOKEN|SECRET|SIGNING_?KEY|_KEY$)", re.IGNORECASE)
# Names the pattern matches that hold no secret, each with what it holds.
NOT_A_SECRET = {"PasswordReset__LinkPage": "the address of the portal page that sets a new password (#1285)"}
failures_before = len(failures)
for name, parameter in main.get("parameters", {}).items():
    if secret_name.search(name) and parameter.get("type") != "securestring":
        fail(f"main.bicep parameter {name} looks like a secret but isn't @secure()")
for name, container in containers.items():
    for variable in container.get("environmentVariables", []):
        if secret_name.search(variable["name"]) and variable["name"] not in NOT_A_SECRET and "value" in variable:
            fail(f"{name}: {variable['name']} is passed as value; a secret must be a secureValue")
if len(failures) == failures_before:
    ok("every secret is a secure parameter and a secureValue")

# 5. Azure Files shares, and MongoDB's data in the group's memory (#650).
volumes = {v["name"]: v for v in properties.get("volumes", [])}
def mounts(container_name):
    return {m["name"]: m["mountPath"] for m in containers.get(container_name, {}).get("volumeMounts", [])}
with open(os.path.join(root, "deploy/azure/nginx/acme.conf.template"), encoding="utf-8") as acme_file:
    state_path = re.search(r"^\s*state_path\s+(\S+);", acme_file.read(), re.M)
state_path = state_path.group(1) if state_path else "(no state_path in acme.conf.template)"
for container_name, path in [("nginx", state_path), ("loki", "/loki"), ("grafana", "/var/lib/grafana")]:
    share = next((v for v, p in mounts(container_name).items() if p == path), None)
    if share and "azureFile" in volumes.get(share, {}):
        ok(f"{container_name} keeps {path} on the Azure Files share {share}")
    else:
        fail(f"{container_name} has no Azure Files share at {path}")
data_volume = next((v for v, p in mounts("mongodb").items() if p == "/data/db"), None)
if data_volume == "mongodb-data" and "emptyDir" in volumes.get(data_volume, {}):
    ok("mongodb keeps /data/db on the emptyDir mongodb-data, not on Azure Files")
else:
    fail(f"mongodb's /data/db should be the emptyDir mongodb-data, got {data_volume}: {volumes.get(data_volume)}")
on_share = sorted(f"{name} ({volume})" for name in ["mongodb", "rabbitmq", "vault"]
                  for volume in mounts(name) if "azureFile" in volumes.get(volume, {}))
if on_share:
    fail(f"MongoDB, RabbitMQ and Vault keep no state on Azure Files, but these mount a share: {', '.join(on_share)}")
else:
    ok("MongoDB, RabbitMQ and Vault mount no Azure Files share")
main_resources = main["resources"] if isinstance(main["resources"], dict) else {r["name"]: r for r in main["resources"]}
share_names = []
for name in main_resources["storage"]["properties"]["parameters"]["shareNames"]["value"]:
    match = re.fullmatch(r"\[variables\('([^']+)'\)\]", name)
    share_names.append(main.get("variables", {})[match.group(1)] if match else name)
if sorted(share_names) == ["acme-data", "grafana-data", "loki-data"]:
    ok(f"the storage account has only the shares {', '.join(share_names)} (no mongodb-data, no caddy-data)")
else:
    fail(f"modules/storage.bicep should create acme-data, loki-data and grafana-data, got {share_names}")

# 6. One source for the scripts: the secret volumes hold the compose files byte for byte.
def secret_files(container_name):
    files = {}
    for volume_name, path in mounts(container_name).items():
        for file_name, content in volumes.get(volume_name, {}).get("secret", {}).items():
            # loadFileAsBase64() compiles to a variable that holds the file's base64 text.
            files[f"{path}/{file_name}"] = resolve(content)
    return files
expected = {
    "mongodb": {"/docker-entrypoint-initdb.d/01-service-users.js": "deploy/compose/mongodb/init/01-service-users.js"},
    "vault": {"/vault/config/start.sh": "deploy/compose/vault/start.sh",
              "/vault/config/seed.sh": "deploy/compose/vault/seed.sh"},
}
for container_name, wanted in expected.items():
    files = secret_files(container_name)
    for mount_path, source in wanted.items():
        content = files.get(mount_path)
        if content is None or content.startswith("["):
            fail(f"{container_name}: {mount_path} isn't mounted from {source}")
        elif base64.b64decode(content) == open(os.path.join(root, source), "rb").read():
            ok(f"{container_name}: {mount_path} is {source}")
        else:
            fail(f"{container_name}: {mount_path} differs from {source}")

# 7. Every service reads its secret from Vault in the group (#17): the address on the group's localhost,
#    the token as a secureValue. Compose gives it the same settings (deploy/compose/services.yml).
infrastructure = {"nginx", "mongodb", "rabbitmq", "vault", "loki", "grafana"}
reads_no_secret = {"member-portal", "mcp-server"}  # channels: no database, no secret (deploy/compose/services.yml)
for name, container in containers.items():
    if name in infrastructure or name in reads_no_secret:
        continue
    variables_of = {v["name"]: v for v in container.get("environmentVariables", [])}
    address = str(variables_of.get("Vault__Address", {}).get("value", ""))
    if "127.0.0.1" in address and "secureValue" in variables_of.get("Vault__Token", {}):
        ok(f"{name} reads its secret from Vault on the group's localhost")
    else:
        fail(f"{name} has no Vault__Address on 127.0.0.1 and Vault__Token as a secureValue")

# 8. The member portal only with a UI version: main.bicepparam sets includeMemberPortal from UI_IMAGE_TAG.
if "member-portal" in containers:
    ok("container member-portal (when it has a release)")
else:
    fail("no container member-portal in the group, with a UI version")
if "member-portal" in containers_for(params_without_path):
    fail("without a UI version the group has member-portal")
else:
    ok("member-portal is in the group only with a UI version")
without_ui, with_ui = bicepparam(params_without_path), bicepparam(params_with_path)
if without_ui.get("includeMemberPortal") is False:
    ok("main.bicepparam without UI_IMAGE_TAG: no member portal")
else:
    fail(f"main.bicepparam without UI_IMAGE_TAG sets includeMemberPortal to {without_ui.get('includeMemberPortal')}, expected false")
if with_ui.get("includeMemberPortal") is True and with_ui.get("uiImageTag") == "1.2.3":
    ok("main.bicepparam with UI_IMAGE_TAG=1.2.3: the member portal 1.2.3")
else:
    fail(f"main.bicepparam with UI_IMAGE_TAG=1.2.3 sets includeMemberPortal {with_ui.get('includeMemberPortal')} "
         f"and uiImageTag {with_ui.get('uiImageTag')}, expected true and 1.2.3")

# The blocks a service merges in with a YAML merge key (<<: *anchor, #1076) are the top-level extension mappings
# `x-<name>: &<anchor>`: anchor name -> its "  key: value" entries.
def compose_anchors(lines):
    anchors, anchor = {}, None
    for line in lines:
        if match := re.fullmatch(r"x-[\w-]+: &([\w-]+)", line):
            anchor = match.group(1)
            anchors[anchor] = {}
        elif anchor is not None and (match := re.fullmatch(r"  (\w+): (.*)", line)):
            anchors[anchor][match.group(1)] = re.sub(r"\s+#.*$", "", match.group(2)).strip().strip('"')
        elif re.fullmatch(r"[^ ].*", line):
            anchor = None
    return anchors

# The settings of a service's environment block in deploy/compose/services.yml (checks 9 and 12), or in another compose
# file (check 19), with the entries of each anchor the block merges in (#1076). A literal entry overrides a merged one.
def compose_environment(service, compose_file="deploy/compose/services.yml"):
    in_service = in_environment = False
    settings = {}
    with open(os.path.join(root, compose_file), encoding="utf-8") as compose:
        lines = compose.read().splitlines()
    anchors = compose_anchors(lines)
    for line in lines:
        if re.fullmatch(r"  [\w-]+:", line):
            in_service, in_environment = line.strip() == f"{service}:", False
        elif in_service and re.fullmatch(r"    environment:", line):
            in_environment = True
        elif in_service and re.fullmatch(r"    \S.*", line):
            in_environment = False
        elif in_service and in_environment and (match := re.fullmatch(r"      <<: (.*)", line)):
            for name in re.findall(r"\*([\w-]+)", match.group(1)):
                for key, value in anchors.get(name, {}).items():
                    settings.setdefault(key, value)
        elif in_service and in_environment:
            match = re.fullmatch(r"      (\w+): (.*)", line)
            if match:
                settings[match.group(1)] = re.sub(r"\s+#.*$", "", match.group(2)).strip().strip('"')
    return settings

# 9. NotificationService's Loki__Url and its database password.
loki = environment("notification-svc").get("Loki__Url", {}).get("value")
if loki == "http://127.0.0.1:3100":
    ok("notification-svc: Loki__Url on the group's localhost")
else:
    fail(f"notification-svc: Loki__Url is {loki!r}, expected 'http://127.0.0.1:3100'")
if main.get("parameters", {}).get("notificationDbPassword", {}).get("type") == "securestring":
    ok("notificationDbPassword is a secure parameter")
else:
    fail("main.bicep has no secure parameter notificationDbPassword")
for name in ["mongodb", "vault"]:
    settings = {v["name"]: v for v in containers.get(name, {}).get("environmentVariables", [])}
    if settings.get("NOTIFICATION_DB_PASSWORD", {}).get("secureValue") == "made-up-notification-db":
        ok(f"{name} gets NOTIFICATION_DB_PASSWORD from notificationDbPassword")
    else:
        fail(f"{name} doesn't get NOTIFICATION_DB_PASSWORD from notificationDbPassword as a secureValue")

# 10. NotificationService is one more entry of the services list (#554): in the group like the others, with or without
#     NOTIFICATION_IMAGE_TAG, and with no switch of its own.
if "includeNotificationService" in json.dumps(main) or "includeNotificationService" in {**without_ui, **with_ui}:
    fail("includeNotificationService still exists")
else:
    ok("includeNotificationService is gone")
for values, version in [(without_ui, "0.1.0"), (with_ui, "4.5.6")]:
    entry = next((s for s in values.get("services", []) if s["context"] == "notification"), None)
    wanted = {"context": "notification", "image": "albertarnason/notificationservice", "imageTag": version}
    if entry == wanted:
        ok(f"main.bicepparam lists NotificationService {version} among the services")
    else:
        fail(f"main.bicepparam's services should have {wanted}, got {entry}")
if "notification-svc" in containers_for(params_without_path):
    ok("without NOTIFICATION_IMAGE_TAG the group still has notification-svc")
else:
    fail("without NOTIFICATION_IMAGE_TAG the group has no notification-svc")
notification = containers.get("notification-svc") or {}
notification_ports = [p.get("port") for p in notification.get("ports", [])]
if notification.get("image") == "albertarnason/notificationservice:4.5.6" and notification_ports == [5004]:
    ok("notification-svc runs albertarnason/notificationservice:4.5.6 on port 5004")
else:
    fail(f"notification-svc runs {notification.get('image')} on {notification_ports}, "
         "expected albertarnason/notificationservice:4.5.6 on [5004]")

# 11. The services (#371, #554, #555, #1341): one container each, on the port Nginx routes to.
#     context in main.bicepparam -> (container, Nginx's variable for it, folder in src/)
SERVICES = {
    "booking": ("booking-svc", "BOOKING_URL", "BookingService"),
    "membership": ("membership-svc", "MEMBERSHIP_URL", "MembershipService"),
    "identity": ("identity-svc", "IDENTITY_URL", "IdentityService"),
    "notification": ("notification-svc", "NOTIFICATION_URL", "NotificationService"),
    "training": ("training-svc", "TRAINING_URL", "TrainingService"),
    "mcp": ("mcp-server", "MCP_SERVER_URL", "McpServer"),
}
nginx = {name: variable.get("value") for name, variable in environment("nginx").items()}
service_port = {}
for context, (name, nginx_variable, _) in SERVICES.items():
    container = containers.get(name)
    if container is None:
        fail(f"no container {name} in the group")
        continue
    upstream = str(nginx.get(nginx_variable, ""))
    match = re.fullmatch(r"http://127\.0\.0\.1:(\d+)", upstream)
    port = int(match.group(1)) if match else None
    problems = []
    if port is None:
        problems.append(f"Nginx's {nginx_variable} is '{upstream}', not http://127.0.0.1:<port>")
    elif port in service_port.values():
        problems.append(f"port {port} is also another service's")
    elif [p.get("port") for p in container.get("ports", [])] != [port]:
        problems.append(f"it listens on {[p.get('port') for p in container.get('ports', [])]}, not on {port} where Nginx routes to it")
    if port is not None and environment(name).get("ASPNETCORE_HTTP_PORTS", {}).get("value") != str(port):
        problems.append(f"ASPNETCORE_HTTP_PORTS is not {port}")
    if problems:
        fail(f"{name}: " + "; ".join(problems))
    else:
        service_port[name] = port
        ok(f"{name} on port {port}, with ASPNETCORE_HTTP_PORTS")

# 12. Each service gets the settings its block in deploy/compose/services.yml has, with 127.0.0.1 in place of the
#     container name, and secrets as secureValue. Nothing is left out but LEFT_OUT, and nothing is added except
#     ASPNETCORE_HTTP_PORTS.
LEFT_OUT = {
    "PaymentProvider__ForwardMockResponseName": "asks the compose payment mock for a declined charge, which only the local stack does (#901)",
    # #717: compose runs the services in Development, where MapOpenApi and MapScalarApiReference are called; the group
    # leaves the key unset, so ASP.NET Core's default, Production, applies (the owner's decision on #717)
    "ASPNETCORE_ENVIRONMENT": "compose runs the services in Development, where MapOpenApi and MapScalarApiReference are called; unset in the group is Production (#717)",
    # #1008: the GC heap cap is sized for the local mem_limit of 256m, so overlapping stacks can't grow into the
    # host's RAM; the group sizes its own containers (dotnetContainer, 0.5 GB), so it doesn't deploy the local cap
    "DOTNET_GCHeapHardLimit": "caps the GC heap under the local compose mem_limit (256m, #1008); the group sizes its own containers (dotnetContainer), so the local cap isn't deployed",
}
# Settings that point out of the group, with the made-up value build_params gives: compose has its own stand-in there.
OUTSIDE_THE_GROUP = {"PaymentProvider__BaseUrl": "https://made-up.mock.pstmn.io"}
# Settings only the group has, with their values (#762): without the header, the Postman Mock Server answers with an
# error, where compose's stand-in approves.
ONLY_IN_THE_GROUP = {"membership-svc": {"PaymentProvider__MockResponseName": "charge-approved"},
                     "identity-svc": {"Smtp__Username": "made-up-sender@example.com"}}
# Settings both have, with another value in the group (#1285, ADR 012): compose mails Mailpit, the group Gmail SMTP,
# and the Nulstillingslink opens the portal on the public address instead of the local gateway.
OWN_VALUE_IN_THE_GROUP = {"identity-svc": {
    "Smtp__Host": "smtp.gmail.com",
    "Smtp__Port": "587",
    "Smtp__Security": "StartTls",
    "Smtp__From": "made-up-sender@example.com",
    "PasswordReset__LinkPage": f"https://{scope.variable('fqdn')}/nulstil-adgangskode",
}}
for name, _, _ in SERVICES.values():
    if name not in containers:
        fail(f"{name}: no container to compare with its compose block")
        continue
    azure, wanted_in_group, problems = environment(name), compose_environment(name), []
    for key, value in wanted_in_group.items():
        if key in LEFT_OUT:
            continue
        got = azure.get(key)
        own_value = OWN_VALUE_IN_THE_GROUP.get(name, {})
        if got is None:
            problems.append(f"compose sets {key}, the group doesn't")
        elif key in own_value:
            if got.get("value") != own_value[key]:
                problems.append(f"{key} is {got.get('value')!r}, expected {own_value[key]!r}")
        elif "${" in value:
            if "secureValue" not in got:
                problems.append(f"{key} must be a secureValue")
        else:
            url = re.fullmatch(r"https?://([^:/]+):(\d+)", value)
            if key in OUTSIDE_THE_GROUP:
                want = OUTSIDE_THE_GROUP[key]
            elif url:
                host, port = url.groups()
                port = service_port.get(host, port)
                want = f"http://127.0.0.1:{port}"
            elif key in ("MongoDb__Host", "RabbitMq__HostName"):  # a bare container name, as in compose
                want = "127.0.0.1"
            else:
                want = value
            if got.get("value") != want:
                problems.append(f"{key} is {got.get('value')!r}, expected {want!r}")
    only_here = ONLY_IN_THE_GROUP.get(name, {})
    for key, want in only_here.items():
        if azure.get(key, {}).get("value") != want:
            problems.append(f"{key} is {azure.get(key, {}).get('value')!r}, expected {want!r}")
    for key in azure:
        if key not in wanted_in_group and key not in only_here and key != "ASPNETCORE_HTTP_PORTS":
            problems.append(f"{key} is not in its compose block")
    if problems:
        fail(f"{name}: " + "; ".join(problems))
    else:
        ok(f"{name} has the settings of its compose block")

# 13. Nginx renders its templates with envsubst from its own environment: every ${...} needs a value. The templates
#     are the compose gateway template and Azure's TLS (ADR 013), mounted byte for byte.
nginx_templates = {"default.conf.template": "deploy/compose/nginx/default.conf.template",
                   "acme.conf.template": "deploy/azure/nginx/acme.conf.template",
                   "tls.listen.template": "deploy/azure/nginx/tls.listen.template"}
template_variables = set()
mounted = secret_files("nginx")
for file_name, source in nginx_templates.items():
    with open(os.path.join(root, source), "rb") as template_file:
        source_bytes = template_file.read()
    template_variables |= set(re.findall(r"\$\{(\w+)\}", source_bytes.decode("utf-8")))
    content = mounted.get(f"/etc/nginx/templates/{file_name}")
    if content and not content.startswith("[") and base64.b64decode(content) == source_bytes:
        ok(f"nginx: /etc/nginx/templates/{file_name} is {source}")
    else:
        fail(f"nginx: /etc/nginx/templates/{file_name} isn't mounted from {source}")
template_variables = sorted(template_variables)
no_value = [name for name in template_variables if not nginx.get(name)]
if no_value:
    fail(f"the Nginx container has no value for {', '.join(no_value)}")
else:
    ok(f"the Nginx container has a value for all {len(template_variables)} variables of its templates")
if nginx.get("SITE_ADDRESS") == "edb-fitlife.switzerlandnorth.azurecontainer.io":
    ok("nginx orders the certificate for the group's FQDN")
else:
    fail(f"nginx's SITE_ADDRESS is {nginx.get('SITE_ADDRESS')}, expected the group's FQDN")

# 14. The demo accounts' passwords: each from its own secret, and none of the made-up ones of .env.example.
identity = environment("identity-svc")
for setting, secret in [("Seed__MedlemPassword", "made-up-demo-medlem"), ("Seed__TraenerPassword", "made-up-demo-traener"),
                        ("Seed__AdminPassword", "made-up-demo-admin")]:
    if identity.get(setting, {}).get("secureValue") == secret:
        ok(f"identity-svc: {setting} is the secret {secret}")
    else:
        fail(f"identity-svc: {setting} is not a secureValue from its own secret ({secret})")
example_passwords = {}
with open(os.path.join(root, "deploy/compose/.env.example"), encoding="utf-8") as env_example:
    for line in env_example.read().splitlines():
        match = re.fullmatch(r"(DEMO_\w+_PASSWORD)=(.+)", line)
        if match:
            example_passwords[match.group(1)] = match.group(2)
if len(example_passwords) != 3:
    fail(f"expected three DEMO_*_PASSWORD in deploy/compose/.env.example, found {len(example_passwords)}")
leaks = []
for folder, _, file_names in os.walk(os.path.join(root, "deploy/azure")):
    for file_name in file_names:
        text = open(os.path.join(folder, file_name), encoding="utf-8", errors="replace").read()
        leaks += [f"{os.path.relpath(os.path.join(folder, file_name), root)} has the password of {key}"
                  for key, password in example_passwords.items() if password in text]
if leaks:
    for leak in leaks:
        fail(leak)
else:
    ok("no password of .env.example is in deploy/azure")

# 15. Booking's demo class schedule: the seed key is the one Program.cs reads (Seed:Enabled on 27 Nov 2026, #255),
#     written as an environment variable (: becomes __), "true" in Azure, and the same key in compose.
with open(os.path.join(root, "src/BookingService/Program.cs"), encoding="utf-8") as program:
    seed_keys = sorted(set(re.findall(r'GetValue<bool>\("(Seed:\w+)"\)', program.read())))
if len(seed_keys) != 1:
    fail(f"expected one seed key read in src/BookingService/Program.cs, found {seed_keys}")
else:
    seed_setting = seed_keys[0].replace(":", "__")
    booking = environment("booking-svc")
    if booking.get(seed_setting, {}).get("value") == "true":
        ok(f"booking-svc: {seed_setting} is 'true', the key Program.cs reads ({seed_keys[0]})")
    else:
        fail(f"booking-svc: {seed_setting} should be 'true' (the key Program.cs reads), got {booking.get(seed_setting)}")
    if seed_setting in compose_environment("booking-svc"):
        ok(f"compose's booking-svc sets the same key, {seed_setting}")
    else:
        fail(f"compose's booking-svc doesn't set {seed_setting}, the key Program.cs reads")

# 16. The member portal's clients call the APIs through the gateway (#599): the key is the one
#     src/MemberPortal.Web/Clients/Identity/IdentityClient.cs names, written as an environment variable (: becomes __), and in
#     the group it is Nginx on localhost, where compose has http://gateway:80.
with open(os.path.join(root, "src/MemberPortal.Web/Clients/Identity/IdentityClient.cs"), encoding="utf-8") as client:
    portal_keys = re.findall(r'BaseUrlConfigurationKey\s*=\s*"([\w:]+)"', client.read())
if len(portal_keys) != 1:
    fail(f"expected one BaseUrlConfigurationKey in src/MemberPortal.Web/Clients/Identity/IdentityClient.cs, found {portal_keys}")
else:
    gateway_setting = portal_keys[0].replace(":", "__")
    want = f"http://127.0.0.1:{scope.variable('gatewayPort')}"
    got = environment("member-portal").get(gateway_setting, {}).get("value")
    if got == want:
        ok(f"member-portal: {gateway_setting} is {want}, Nginx in the group")
    else:
        fail(f"member-portal: {gateway_setting} should be {want!r} (Nginx in the group), got {got!r}")
    if gateway_setting in compose_environment("member-portal"):
        ok(f"compose's member-portal sets the same key, {gateway_setting}")
    else:
        fail(f"compose's member-portal doesn't set {gateway_setting}, the key the portal reads")

# 17. The HTTP probes (#697). A failing liveness probe restarts the container, and /health fails while a consumer
#     has no RabbitMQ, so a service that reads from RabbitMQ answers liveness on /health/live (#303).
def code_contains(folder, text):
    return any(text in open(path, encoding="utf-8-sig").read()
               for path in glob.glob(os.path.join(root, "src", folder, "**", "*.cs"), recursive=True))

# (container, its port in the template, its folder in src/ if it is a service)
probed = [("nginx", scope.variable("gatewayPort"), None), ("member-portal", scope.variable("uiPort"), None)]
probed += [(name, scope.variable("servicePorts").get(context), folder) for context, (name, _, folder) in SERVICES.items()]
for name, port, folder in probed:
    container = containers.get(name) or {}
    consumes = folder is not None and code_contains(folder, "AddEventConsumer<")
    maps_live = folder is not None and code_contains(folder, 'MapHealthChecks("/health/live"')
    liveness = "/health/live" if consumes or maps_live else "/health"
    problems = []
    if consumes and not maps_live:
        problems.append(f"src/{folder} reads from RabbitMQ but maps no /health/live")
    for probe, path in [("livenessProbe", liveness), ("readinessProbe", "/health")]:
        http_get = (container.get(probe) or {}).get("httpGet", {})
        if http_get.get("path") != path or http_get.get("port") != port:
            problems.append(f"{probe} should be GET {path} on {port}, got {http_get}")
    if problems:
        fail(f"{name}: " + "; ".join(problems))
    else:
        ok(f"{name}: liveness on {liveness}, readiness on /health, port {port}")

# 18. The MCP server (#555): one more entry of the services list, at the version MCP_IMAGE_TAG gives, and Loki__Url on
#     the group's localhost.
for values, version in [(without_ui, "0.1.0"), (with_ui, "7.8.9")]:
    entry = next((s for s in values.get("services", []) if s["context"] == "mcp"), None)
    wanted = {"context": "mcp", "image": "albertarnason/mcpserver", "imageTag": version}
    if entry == wanted:
        ok(f"main.bicepparam lists the MCP server {version} among the services")
    else:
        fail(f"main.bicepparam's services should have {wanted}, got {entry}")
mcp = containers.get("mcp-server") or {}
if mcp.get("image") == "albertarnason/mcpserver:7.8.9":
    ok("mcp-server runs albertarnason/mcpserver:7.8.9")
else:
    fail(f"mcp-server runs {mcp.get('image')}, expected albertarnason/mcpserver:7.8.9")
loki = environment("mcp-server").get("Loki__Url", {}).get("value")
if loki == "http://127.0.0.1:3100":
    ok("mcp-server: Loki__Url on the group's localhost")
else:
    fail(f"mcp-server: Loki__Url is {loki!r}, expected 'http://127.0.0.1:3100'")

# 19. Loki and Grafana (#277). Each on its own port, with HTTP probes; their data on Azure Files (check 5).
monitoring = {"loki": "/ready", "grafana": "/grafana/api/health"}
monitoring_port = {}
for name, health_path in monitoring.items():
    container = containers.get(name) or {}
    ports = [p.get("port") for p in container.get("ports", [])]
    others = {p.get("port") for other, c in containers.items() if other != name for p in c.get("ports", [])}
    problems = []
    if len(ports) != 1:
        problems.append(f"it should listen on one port, got {ports}")
    elif ports[0] in others:
        problems.append(f"port {ports[0]} is also another container's")
    else:
        monitoring_port[name] = ports[0]
    for probe in ("livenessProbe", "readinessProbe"):
        http_get = (container.get(probe) or {}).get("httpGet", {})
        if http_get.get("path") != health_path or ports[:1] != [http_get.get("port")]:
            problems.append(f"{probe} should be GET {health_path} on its port, got {http_get}")
    if problems:
        fail(f"{name}: " + "; ".join(problems))
    else:
        ok(f"{name} on its own port {ports[0]}, probed on {health_path}")

# Loki's config and Grafana's provisioning are the compose files byte for byte, mounted where compose mounts them.
def mounted_as_compose(container_name, folder, mount_path):
    wanted = {}
    for path in sorted(glob.glob(os.path.join(root, folder, "**", "*"), recursive=True)):
        if os.path.isfile(path):
            wanted[f"{mount_path}/{os.path.relpath(path, os.path.join(root, folder)).replace(os.sep, '/')}"] = path
    files = {path: content for path, content in secret_files(container_name).items() if path.startswith(mount_path + "/")}
    problems = [f"{p} isn't mounted" for p in wanted if p not in files]
    problems += [f"{p} is not in {folder}" for p in files if p not in wanted]
    problems += [f"{p} differs from {os.path.relpath(wanted[p], root)}" for p in wanted
                 if p in files and (files[p].startswith("[") or base64.b64decode(files[p]) != open(wanted[p], "rb").read())]
    if not wanted:
        problems.append(f"no files in {folder}")
    if problems:
        fail(f"{container_name}: " + "; ".join(problems))
    else:
        ok(f"{container_name}: the {len(wanted)} file(s) of {folder} at {mount_path}, byte for byte")
mounted_as_compose("loki", "deploy/compose/loki", "/etc/loki")
mounted_as_compose("grafana", "deploy/compose/grafana/provisioning", "/etc/grafana/provisioning")
loki_command = (containers.get("loki") or {}).get("command")
if loki_command and "-config.file=/etc/loki/loki.yml" in loki_command:
    ok("loki starts with -config.file=/etc/loki/loki.yml, as in compose")
else:
    fail(f"loki should start with -config.file=/etc/loki/loki.yml, as in compose, got {loki_command}")

# The admin password: a @secure() parameter, reaching Grafana as a secureValue, never a literal.
if main.get("parameters", {}).get("grafanaAdminPassword", {}).get("type") == "securestring":
    ok("grafanaAdminPassword is a secure parameter")
else:
    fail("main.bicep has no secure parameter grafanaAdminPassword")
admin_password = environment("grafana").get("GF_SECURITY_ADMIN_PASSWORD", {})
if admin_password.get("secureValue") == "made-up-grafana-admin" and "value" not in admin_password:
    ok("grafana: GF_SECURITY_ADMIN_PASSWORD is the secret GRAFANA_ADMIN_PASSWORD, as a secureValue")
else:
    fail("grafana: GF_SECURITY_ADMIN_PASSWORD is not a secureValue from GRAFANA_ADMIN_PASSWORD")

# Grafana gets the settings of its compose block: Loki on the group's localhost, and the public address under /grafana/.
loki_url = f"http://127.0.0.1:{monitoring_port.get('loki')}"
grafana_url = f"http://127.0.0.1:{monitoring_port.get('grafana')}"
grafana, problems = environment("grafana"), []
for key, value in compose_environment("grafana", "deploy/compose/monitoring.yml").items():
    got = grafana.get(key)
    if key == "LOKI_URL":
        want = loki_url
    elif key == "GF_SERVER_ROOT_URL":
        want = f"https://{scope.variable('fqdn')}/grafana/"
    else:
        want = None if "${" in value else value
    if got is None:
        problems.append(f"compose sets {key}, the group doesn't")
    elif want is not None and got.get("value") != want:
        problems.append(f"{key} is {got.get('value')!r}, expected {want!r}")
    elif want is None and not (got.get("value") or got.get("secureValue")):
        problems.append(f"{key} has no value")
for key in grafana:
    if key not in compose_environment("grafana", "deploy/compose/monitoring.yml"):
        problems.append(f"{key} is not in its compose block")
if problems:
    fail("grafana: " + "; ".join(problems))
else:
    ok(f"grafana has the settings of its compose block, with LOKI_URL {loki_url} and /grafana/ on the public address")

# Nginx's /grafana/ route and the member portal's log lines reach the containers.
if nginx.get("GRAFANA_URL") == grafana_url:
    ok(f"nginx: GRAFANA_URL is {grafana_url}, the grafana container")
else:
    fail(f"nginx: GRAFANA_URL is {nginx.get('GRAFANA_URL')!r}, expected {grafana_url!r} (the grafana container)")
portal_loki = environment("member-portal").get("Loki__Url", {}).get("value")
if portal_loki == loki_url:
    ok(f"member-portal: Loki__Url is {loki_url}, the loki container")
else:
    fail(f"member-portal: Loki__Url is {portal_loki!r}, expected {loki_url!r} (the loki container)")

# 20. The payment provider (#762). With an address, check 12 checks membership-svc's three settings. Without one it has
#     none of them: a monthly charge with no provider would only fail.
for values_path, case in [(params_without_path, "unset"), (params_empty_mock_path, "empty")]:
    membership = {v["name"] for v in containers_for(values_path)["membership-svc"].get("environmentVariables", [])}
    got = sorted(membership & {"PaymentProvider__BaseUrl", "MonthlyCharge__Enabled", "PaymentProvider__MockResponseName"})
    if got:
        fail(f"with PAYMENT_PROVIDER_MOCK_URL {case}, membership-svc gets {', '.join(got)}, expected none of them")
    elif "RabbitMq__HostName" not in membership:
        fail(f"with PAYMENT_PROVIDER_MOCK_URL {case}, membership-svc lost its other settings")
    else:
        ok(f"with PAYMENT_PROVIDER_MOCK_URL {case}: no payment provider address and no monthly charge")

# 21. TrainingService (#1341): one more entry of the services list, at the version TRAINING_IMAGE_TAG gives, on port 5006
#     where Nginx's TRAINING_URL points. Checks 7, 11, 12 and 17 check its Vault, port, settings and probes.
for values, version in [(without_ui, "0.1.0"), (with_ui, "6.7.8")]:
    entry = next((s for s in values.get("services", []) if s["context"] == "training"), None)
    wanted = {"context": "training", "image": "albertarnason/trainingservice", "imageTag": version}
    if entry == wanted:
        ok(f"main.bicepparam lists TrainingService {version} among the services")
    else:
        fail(f"main.bicepparam should list {wanted} among the services, got {entry}")
training = containers.get("training-svc") or {}
training_ports = [p.get("port") for p in training.get("ports", [])]
if training.get("image") == "albertarnason/trainingservice:6.7.8" and training_ports == [5006]:
    ok("training-svc runs albertarnason/trainingservice:6.7.8 on port 5006")
else:
    fail(f"training-svc runs {training.get('image')} on {training_ports}, "
         "expected albertarnason/trainingservice:6.7.8 on [5006]")
if nginx.get("TRAINING_URL") == "http://127.0.0.1:5006":
    ok("nginx: TRAINING_URL is http://127.0.0.1:5006, training-svc")
else:
    fail(f"nginx: TRAINING_URL is {nginx.get('TRAINING_URL')!r}, expected 'http://127.0.0.1:5006' (training-svc)")

# Its database user: MongoDB's init script creates one per name in SERVICE_DATABASES, and Vault's seed writes
# secret/<name>-svc for each (check 6), so the group's list is compose's, with each password from its secure parameter.
if main.get("parameters", {}).get("trainingDbPassword", {}).get("type") == "securestring":
    ok("trainingDbPassword is a secure parameter")
else:
    fail("main.bicep has no secure parameter trainingDbPassword")
with open(os.path.join(root, "deploy/compose/infrastructure.yml"), encoding="utf-8") as infrastructure_file:
    compose_databases = compose_anchors(infrastructure_file.read().splitlines()).get("service-secrets", {}).get("SERVICE_DATABASES")
for name in ["mongodb", "vault"]:
    settings = environment(name)
    got = settings.get("SERVICE_DATABASES", {}).get("value")
    if compose_databases and got == compose_databases:
        ok(f"{name}: SERVICE_DATABASES is compose's, {got!r}")
    else:
        fail(f"{name}: SERVICE_DATABASES is {got!r}, expected compose's {compose_databases!r}")
    if settings.get("TRAINING_DB_PASSWORD", {}).get("secureValue") == "made-up-training-db":
        ok(f"{name} gets TRAINING_DB_PASSWORD from trainingDbPassword")
    else:
        fail(f"{name} doesn't get TRAINING_DB_PASSWORD from trainingDbPassword as a secureValue")

# 22. Glemt adgangskode (#1285, ADR 012). The Gmail settings and the public link page are compared in check 12; here the
#     app password: a @secure() parameter that only Vault gets, which its seed writes into secret/identity-svc.
if main.get("parameters", {}).get("smtpPassword", {}).get("type") == "securestring":
    ok("smtpPassword is a secure parameter")
else:
    fail("main.bicep has no secure parameter smtpPassword")
smtp_password = environment("vault").get("SMTP_PASSWORD", {})
if smtp_password.get("secureValue") == "made-up-smtp-app-password" and "value" not in smtp_password:
    ok("vault gets SMTP_PASSWORD from smtpPassword as a secureValue")
else:
    fail("vault doesn't get SMTP_PASSWORD from smtpPassword as a secureValue")
holders = sorted(name for name, container in containers.items() if name != "vault"
                 and any(v.get("secureValue") == "made-up-smtp-app-password" for v in container.get("environmentVariables", [])))
if holders:
    fail(f"only vault should get the SMTP app password, but {', '.join(holders)} do too")
else:
    ok("no container but vault gets the SMTP app password")

# 23. The ACME directory (ADR 013). deploy.yml passes the repository variable ACME_DIRECTORY_URL, which GitHub turns into
#     '' when it isn't set, so unset and empty both mean Let's Encrypt production; a set one (staging) goes through.
production_directory = "https://acme-v02.api.letsencrypt.org/directory"
for values_path, case, expected in [(params_without_path, "unset", production_directory),
                                    (params_empty_mock_path, "empty", production_directory),
                                    (params_with_path, "set to staging", "https://acme-staging-v02.api.letsencrypt.org/directory")]:
    got = {v["name"]: v.get("value") for v in containers_for(values_path)["nginx"].get("environmentVariables", [])}.get("ACME_DIRECTORY_URL")
    if got == expected:
        ok(f"with ACME_DIRECTORY_URL {case}: nginx orders from {expected}")
    else:
        fail(f"with ACME_DIRECTORY_URL {case}: nginx's ACME_DIRECTORY_URL is {got!r}, expected {expected}")

if failures:
    print(f"\n{len(failures)} check(s) failed", file=sys.stderr)
    sys.exit(1)
print("\nall checks passed")
PY
