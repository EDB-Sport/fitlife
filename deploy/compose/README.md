# Local Docker Compose stack

The infrastructure for a laptop and for CI. Services, Newman and the Azure deploy (#10) share this setup.

| Group | File | Contains |
|---|---|---|
| infrastructure | `infrastructure.yml` | MongoDB (one database and one user per service), RabbitMQ with the management UI, Vault in dev mode with the services' secrets |
| services | `services.yml` | The Nginx gateway; services and UIs join here as they are built (#18, #8) |
| monitoring | `monitoring.yml` | Loki and Grafana, with the datasource, dashboards and alert rules as code (#6) |

`compose.yaml` includes every group. Image versions are pinned, never `:latest`.

## Light stack and full stack

`loki`, `grafana` and `mock-server` sit behind the compose profile `full` (#1009). `.env.example` sets
`COMPOSE_PROFILES=full`, so the commands below start every container, as before. The light stack leaves those
three out; it is what `tools/dev/preview.sh` starts by default, and `tools/dev/preview.sh <pr> --full` starts every
container. An existing `.env` written before #1009 has no `COMPOSE_PROFILES` line: add `COMPOSE_PROFILES=full`
to it, or a plain `up` starts the light stack.

| Set | Containers | Start it with (from this folder) |
|---|---|---|
| full, the default | all 15: MongoDB, RabbitMQ, Vault, Mailpit, mock-server, Loki, Grafana, the gateway and the seven services | `docker compose up -d --wait` |
| light | the same without `loki`, `grafana` and `mock-server` (12 containers) | `COMPOSE_PROFILES= docker compose up -d --wait` |

Vault is not in the profile: identity, booking, membership and notification read their secrets from it at startup,
so no stack starts without it. Nothing in startup, `/health` or the member-portal log-in needs Loki, Grafana or the
mock server: without Loki the log lines are only in `docker logs`, `/grafana/` answers 502, and a payment ("Bliv
medlem", "Betal nu") fails. Use the full stack for the Grafana dashboards, the payment flows, the mock-tests
collections and `tools/ci/api-tests.sh`.

## On a Mac

From the repo root, first generate the status page's feature progress (needs `gh` or `gh.exe`, logged in, and `jq`):

```bash
tools/dev/feature-status.sh
```

Without that file the status page says "ikke genereret" under "Funktionsfremdrift". The file is a snapshot, so run the script again after milestones or issues change. Then start the stack:

```bash
cd deploy/compose && cp .env.example .env && docker compose up -d --wait
```

Then open the status page at http://localhost:8080/.

Port 8080 taken? Shift every port with `ports.sh` (#585, "Two stacks side by side" below), still in `deploy/compose/`:

```bash
PORT_OFFSET=100 . ./ports.sh && docker compose -p fitlife-2 up -d --wait
```

The status page is then at http://localhost:8180/.

With the stack up, run the smoke collection against it from `deploy/compose/` (the profile `newman` keeps `docker compose up` from starting it, #724):

```bash
docker compose run --rm newman
```

The HTML report lands in `status/newman/smoke-thin-slice.html`, and the status page links it. The status page serves it without a log-in, so the run leaves every request's and response's headers and bodies out of it (`--reporter-htmlextra-skipSensitiveData`, #952): the log-in's password, its token and the bearer header aren't in it. It is still for a local stack with the made-up passwords of `.env.example` only. Stop that stack in the same shell with `docker compose -p fitlife-2 down`.

## Start and stop

Run `tools/dev/feature-status.sh` from the repo root before the first start, and again after milestones or issues change, as under "On a Mac". Without it the status page says "ikke genereret" under "Funktionsfremdrift".

From this folder (`deploy/compose/`):

```bash
cp .env.example .env
```

```bash
docker compose up -d --wait
```

`--wait` returns when every container's healthcheck passes. Then:

| What | Where (port + `PORT_OFFSET` when `ports.sh` is sourced, "Two stacks side by side") |
|---|---|
| Gateway | http://localhost:8080 (`/health`, `/api/<context>/...`) |
| Member portal | http://localhost:8080/ through the gateway (the `member-portal` container, #204) |
| RabbitMQ management | http://localhost:15672, user and password from `.env` |
| Vault | http://localhost:8200, log in with `VAULT_DEV_ROOT_TOKEN` from `.env` |
| MongoDB | `mongodb://localhost:27018` (27018, so it doesn't clash with a local MongoDB on 27017) |
| Grafana | http://localhost:8080/grafana/, user and password `GRAFANA_ADMIN_*` from `.env` |
| Loki | http://localhost:3100 (`/ready`, push and query API), for services run outside compose |
| Mock server | http://localhost:8090 (`MOCK_SERVER_HOST_PORT`), the stand-in for the payment provider and account registration (below) |
| Mailpit | http://localhost:8025 (`MAILPIT_HOST_PORT`), the mail the stack sent, e.g. a Nulstillingslink (below) |

Stop, keeping the data:

```bash
docker compose down
```

Stop and delete the data (MongoDB then creates the users again on the next start):

```bash
docker compose down -v
```

**After you change a service, rebuild its image.** `up` builds a `fitlife/*:local` image only when it doesn't exist yet. Once it does, `up` reuses it, so the stack runs your old code. Rebuild with:

```bash
docker compose up -d --wait --build
```

Rebuild and restart one service only, here Booking:

```bash
docker compose up -d --wait --build booking-svc
```

`tools/ci/api-tests.sh` does the same with `API_TESTS_BUILD=1 tools/ci/api-tests.sh`. Without the switch it reuses the images it has, as before. CI starts on a fresh runner with no images, so it builds them either way (#284).

### Pull the images of `develop` instead of building them

Every merge into `develop` builds, scans and pushes the images of the services that need one to Docker Hub as `albertarnason/<service>:develop` and `:sha-<short>` (`.github/workflows/develop-images.yml`, #340). `compose.develop.yml` makes the stack run them instead of building, which is much faster than a first build (most of that time is downloading base images):

```bash
docker compose -f compose.yaml -f compose.develop.yml up -d --wait
```

`pull_policy: always` pulls the newest `:develop` on every `up`. To run one service from your own code, leave the override out and build from source (`docker compose up -d --wait --build`). `:develop` is a moving tag, allowed only in `compose.develop.yml` (`tools/ci/image-versions.sh`); the other compose files, CI and the api-tests build the PR's code from source. A run delivers every service whose `:develop` image is missing or older than its source (it compares with the image's revision label, not with the previous push), so a skipped or failed run is made up by the next one. The released versions (`X.Y.Z`, `latest`) are still the release's alone.

## Run one service from your IDE

Run one service from your IDE or with `dotnet watch`, against the rest of the stack in compose (#525). Every service has a launch profile named `stack`. It runs on the port below and reaches MongoDB (27018), Vault (8200), RabbitMQ (5672), Loki (3100) and the gateway (8080) on your machine. The gateway still runs in compose. You point it at your service with that service's `*_URL` variable, and the other services stay in compose.

| Service in compose | Project | Port of the `stack` profile | Gateway variable |
|---|---|---|---|
| `booking-svc` | `src/BookingService` | 5080 | `BOOKING_URL` |
| `identity-svc` | `src/IdentityService` | 5003 | `IDENTITY_URL` |
| `mcp-server` | `src/McpServer` | 5005 | `MCP_SERVER_URL` |
| `member-portal` | `src/MemberPortal.Web` | 5066 | `MEMBER_PORTAL_URL` |
| `membership-svc` | `src/MembershipService` | 5082 | `MEMBERSHIP_URL` |
| `notification-svc` | `src/NotificationService` | 5083 | `NOTIFICATION_URL` |
| `training-svc` | `src/TrainingService` | 5084 | `TRAINING_URL` |

Booking, here. From this folder, with the stack up:

1. Stop the service in compose: `docker compose stop booking-svc`
2. Point the gateway at your machine: `BOOKING_URL=http://host.docker.internal:5080 docker compose up -d --wait --no-deps gateway`
3. Run the service. The profile has no Vault token (it's in your `.env`), so pass it in. From the repo root: `Vault__Token=$(sed -n 's/^VAULT_DEV_ROOT_TOKEN=//p' deploy/compose/.env) dotnet watch --project src/BookingService --launch-profile stack`. In an IDE, pick the profile `stack` and add `Vault__Token` to its environment variables there (not in the committed file). McpServer and MemberPortal.Web read no Vault and need no token.

Requests through http://localhost:8080/api/booking/ now reach your service. Go back to the service in compose:

```bash
docker compose up -d --wait --no-deps gateway booking-svc
```

Without `BOOKING_URL` in the shell, the gateway gets its default `http://booking-svc:8080` again. Every `*_URL` in `services.yml` defaults to the service in compose, so `docker compose up` without them runs the stack as before.

- Booking's profile asks Membership through the gateway (`http://localhost:8080/api/membership/`), since `membership-svc` has no port on your machine.
- **Linux:** `host.docker.internal` works only with Docker Desktop. With Docker Engine, use the address of the stack's network gateway instead (`docker network inspect fitlife_default -f '{{(index .IPAM.Config 0).Gateway}}'`), and let the service listen there: `dotnet watch --project src/BookingService --launch-profile stack -- --urls http://0.0.0.0:5080`.

## Local builds: base images

A local build uses the base images already on your machine. The cheapest source comes first:

- **(a)** pull the published `:develop` images from Docker Hub instead of building (`compose.develop.yml`, #340; see "Pull the images of `develop` instead of building them" above);
- **(b)** build with the base images in your local cache. This is what `docker compose up --build` does, and the compose files never force a pull (no `--pull`, no `pull: true`);
- **(c)** download the base images from MCR (`mcr.microsoft.com`) only as a last resort.

A first build with no base images on disk is slow because of MCR, not the build: on 2026-11-25 the first `docker compose up` took about 10 minutes for three images, and the SDK image alone is about 272 MB, downloaded at about 40 KB/s. After that, a rebuild downloads no base images.

**Probe: does a build with the base images on disk pull anything?** This scratch build names its base under an unreachable registry host (`127.0.0.1:9`), so a build that reaches a registry would fail. It passes only when the base comes from the local image store:

```bash
mkdir -p /tmp/local-build-probe && cd /tmp/local-build-probe
docker tag alpine:3.24.4 127.0.0.1:9/mcr/aspnet:10.0-alpine   # any image you have
printf 'FROM 127.0.0.1:9/mcr/aspnet:10.0-alpine\nRUN echo built\n' > Dockerfile
printf 'services:\n  probe:\n    build: .\n    image: probe-local:local\n' > compose.yaml
docker compose build && docker compose build   # both succeed: the second one pulled nothing
cd / && rm -rf /tmp/local-build-probe && docker rmi -f probe-local:local 127.0.0.1:9/mcr/aspnet:10.0-alpine
```

A floating tag (such as `aspnet:10.0-alpine`) doesn't change this: a tag that exists in the local store is used without a registry check. It was measured with the default Docker builder. A `docker-container` builder (e.g. CI's buildx) may differ.

One group on its own: `docker compose -f infrastructure.yml up -d --wait`.

Two stacks side by side (two worktrees, a PR preview): give the second its own project name and shift its ports with `PORT_OFFSET` (#585). Compose can't add numbers, so source `ports.sh` first; it exports every `*_PORT` above as its default + `PORT_OFFSET` and prints the ports:

```bash
cd deploy/compose
PORT_OFFSET=100 . ./ports.sh && docker compose -p fitlife-2 up -d --wait
```

The gateway is then on http://localhost:8180, MongoDB on 28018, and so on. A `*_PORT` already set in your shell wins; `.env`'s `*_PORT` lines are not used while `ports.sh` is sourced. Stop it with `docker compose -p fitlife-2 down` in the same shell. Without `ports.sh` nothing changes (offset 0), as in CI. A Postman run against the second stack needs `--env-var baseUrl=http://localhost:$GATEWAY_PORT`. Inside the stack the containers reach each other on their container ports, so the offset changes only what your machine sees. `port-offset.test.sh` checks that every published port moves.

## Mock server

The `mock-server` container (WireMock, in `infrastructure.yml`) stands in for the external systems, so the stack and `api-tests` don't depend on Postman's cloud (#279). It serves the saved examples of `tests/postman/mocks/*.mock.postman_collection.json` and picks one the way the Postman Mock Server does: by the `x-mock-response-name` header, else by `x-mock-response-code`, else the first example saved for that path.

**A member in Betaling mangler (#901).** Membership forwards a request's `x-mock-response-name` to the payment mock, only in compose (`PaymentProvider__ForwardMockResponseName`). On http://localhost:8080/bliv-medlem, tick "Lokal test: afvis den første betaling" (shown only with `DevTools__Enabled`). The first fee gets the mock's `charge-declined` example, so the membership starts in Betaling mangler. "Betal nu" on Mit medlemskab then pays with the approved example, and the membership becomes Aktiv.

The mappings in `mock-server/mappings/` are made from the collections, except `alert-webhook.json`: that one is hand-written as the answer to the alert acceptance check's webhook (#1151). Don't edit the generated ones by hand. After changing a collection, run `tools/ci/mock-mappings.sh --write` and commit both. `tools/ci/mock-mappings.test.sh` fails when they differ.

Which mock each environment uses:

| Where | Payment provider | Account registration |
|---|---|---|
| compose (`membership-svc`) | `http://mock-server:8080` (`PaymentProvider__BaseUrl`) | – (no service calls it yet) |
| `environments/ci` (`api-tests`) | `http://localhost:8090` (`paymentProviderMockUrl`) | `http://localhost:8090` (`accountRegistrationMockUrl`) |
| `environments/local`, `environments/azure` | – (no collection calls it there) | the public Postman Mock Server |
| Azure (`membership-svc`) | the Postman Mock Server in the repository variable `PAYMENT_PROVIDER_MOCK_URL` (`tests/postman/README.md`) | – (no service calls it yet) |

`api-tests` also runs each mock-tests collection once more against the public Postman Mock Server, with `environments/local`. Its report is the project's evidence for the mock server. A failure there only warns, because Postman's cloud is not ours to fix.

## Mailpit: the stack's e-mail

Identity sends a Nulstillingslink ("Glemt adgangskode", `POST /api/identity/password-reset`, #1097) by e-mail. In compose
it goes to Mailpit (`mailpit` in `infrastructure.yml`), a local mail catcher, over SMTP on the compose network
(`Smtp__*` on `identity-svc` in `services.yml`), so nothing leaves the machine and no provider or secret is needed.
Read it at http://localhost:8025 (`MAILPIT_HOST_PORT`). The link points at the stack's gateway. Azure sends through
the real provider instead (ADR 012, `docs/adr/012-mail-provider.md`). `mail-catcher.test.sh` checks the wiring.

## Passwords

`.env` (git-ignored) holds every password; the compose files hold none. `.env.example` has made-up values, which CI uses as they are. Change them in your own `.env`. In Azure the passwords are secure Bicep parameters instead (section 9a).

The services don't read `.env`: they get their secrets from Vault (below).

The demo accounts' passwords (`DEMO_*_PASSWORD`) go from `.env` straight to `identity-svc`, which seeds the accounts, and to `member-portal`, whose status page logs in as them (#718). They are made-up demo data, not the service's secrets, so they aren't in Vault.

## Vault

Course rule #9: secrets live in Vault, never in code or committed files (#17).

Vault runs in **dev mode** (`hashicorp/vault`, pinned): in memory, unsealed, with one root token, `VAULT_DEV_ROOT_TOKEN` from `.env`. Because a restart empties it, `vault/start.sh` starts the server and then runs `vault/seed.sh`, which writes the values from `.env` into Vault. The healthcheck passes only after that, so a service that waits for Vault to be healthy always finds its secrets.

Each service has one secret, `secret/<name>-svc`, for every name in `SERVICE_DATABASES`. Its keys are configuration keys, so the service can load them into `IConfiguration` as they are:

| Key | From `.env` |
|---|---|
| `MongoDb:Password` | `<NAME>_DB_PASSWORD`, the service's own database user |
| `RabbitMq:Username`, `RabbitMq:Password` | `RABBITMQ_USERNAME`, `RABBITMQ_PASSWORD` |
| `Jwt:SigningKey` | `JWT_SIGNING_KEY` |

**How a service reads it:** `await builder.Configuration.AddVaultAsync()` from `libs/FitLife.Configuration` loads the secret at startup, and the code reads `configuration["MongoDb:Password"]` like any other setting. The service's `appsettings.json` names its secret (`"Vault": { "Path": "booking-svc" }`), and compose gives it `Vault__Address: http://vault:8200` and `Vault__Token` from `VAULT_DEV_ROOT_TOKEN`. Vault and the service start together, so the service waits: while Vault doesn't answer, or answers 404 (not seeded yet) or 5xx, it tries again every second, for up to `Vault:WaitSeconds` (60). A wrong token (403) stops it at once. Either way the log has the HTTP status and the secret's path, never the token. Without `Vault:Address` (`dotnet run`, the tests) nothing is loaded.

Read one by hand:

```bash
docker compose exec vault vault kv get secret/booking-svc
```

A new secret: add it to `.env.example`, to the `vault` service's environment in `infrastructure.yml`, and to `vault/seed.sh`.

`vault/seed.test.sh` is the acceptance check: it starts Vault on its own in a separate compose project, reads every secret back, restarts Vault and checks the secrets are back.

**For the report:** dev-mode Vault keeps its secrets in memory only, has a single root token that every service would share, and serves plain HTTP. That is fine for a laptop and for the exam deploy, where it's seeded from secure parameters on every start, but not for production. Production would run Vault with persistent storage (integrated Raft storage), TLS, auto-unseal and one policy and token (or AppRole) per service, so a service can read only its own `secret/<name>-svc`. On Azure the simpler choice is **Azure Key Vault**, with each container's managed identity given read access to its own secrets.

## MongoDB: one database per service

`mongodb/init/01-service-users.js` runs the first time MongoDB starts with an empty volume. For each name in `SERVICE_DATABASES` it creates the database `<name>` and the user `<name>-svc` with `readWrite` on that database only, so a service can't read another service's data (`docs/TECHNICAL_REFERENCE.md` section 1).

The container runs mongod with `--wiredTigerCacheSizeGB 0.25` and `mem_limit: 512m` (#1007): WiredTiger's cache defaults to half of (RAM − 1 GB), so a stack or a test run could take several GB of a 10 GB WSL VM and stall the machine. The integration tests' MongoDB containers cap the cache the same way (`tests/FitLife.MongoDb.Testing`, #1007). `mongodb-cache.test.sh` checks both settings.

A service's connection string inside the stack:

```
mongodb://booking-svc:<BOOKING_DB_PASSWORD>@mongodb:27017/booking?authSource=booking
```

**MongoDB 8 won't start on Linux kernels 6.19 to 7.0.13** ("MongoDB cannot start: Linux kernel versions 6.19.0 through 7.0.13 have a known incompatibility", MongoDB SERVER-121912). Docker Desktop versions with such a kernel hit this. Check with `docker info --format '{{.KernelVersion}}'`. Update Docker Desktop, or until then add `MONGO_IMAGE=mongo:8.2`, which starts on these kernels, to your own `.env` (#646). A data volume that another MongoDB major version wrote may not start under it: `docker compose down -v` removes the volumes, with all local data. The integration tests read the same variable from the environment (`tests/README.md`).

## The gateway

`nginx/default.conf.template` is rendered by the nginx image's `envsubst` at start, so the upstream addresses are environment variables (`BOOKING_URL`, `MEMBERSHIP_URL`, `IDENTITY_URL`, `MCP_SERVER_URL`, `MEMBER_PORTAL_URL`, `GRAFANA_URL` in `services.yml`). Azure mounts the same file with `http://127.0.0.1:<port>` addresses instead (`deploy/azure/`, #10). Every variable must be set, or Nginx won't start.

- `/api/<context>/<path>` reaches the service as `/<path>`, e.g. `/api/booking/reservations/42` → `http://booking-svc:8080/reservations/42`.
- `/mcp` reaches the MCP server (the `mcp-server` container, #213) with the path unchanged.
- Every other path goes to the member portal (Blazor UI, the `member-portal` container) unchanged, with WebSocket upgrade for Blazor's SignalR connection. Open the member portal at http://localhost:8080/. Running it with `dotnet run` instead, it reaches the stack's APIs through `Gateway:BaseUrl` (`http://localhost:8080` in `appsettings.Development.json`).
- A route whose service isn't running answers 502; the gateway itself still starts.
- Log-in (`POST /api/identity/tokens`), the password change (`PUT /api/identity/accounts/me/password`, #1195) and the password reset (`POST /api/identity/password-reset` and `POST /api/identity/password-reset/confirm`, #1097), all in the same zone, each also with a trailing slash or in any letter case (#1261), are limited per client address, `LOGIN_RATE_LIMIT` with a burst of `LOGIN_RATE_BURST` (10 a minute and 10 at once in `.env.example`); above that the gateway answers 429 and Identity never sees the request (#366).
- The gateway passes on the caller's `X-Correlation-ID`, or sets a new one, and returns it in the response (section 7).
- `/grafana/` reaches Grafana (`GRAFANA_URL`) with the path unchanged, since Grafana serves itself under `/grafana/`. WebSocket upgrades are passed on (Grafana Live).

## Adding a service

1. Add the service to `services.yml`: name it `<name>-svc`, listen on 8080, and merge the shared blocks it needs instead of repeating their values (#1076): `<<: *service-memory` under the service, the blocks it uses (`*dotnet-env`, `*vault-env`, `*mongodb-env`, `*rabbitmq-env`) in its `environment`, and `<<: *healthcheck` under `healthcheck`. Several merge as a sequence, `<<: [*a, *b]`; the blocks are defined at the top of the file. Its passwords come from Vault, at `secret/<name>-svc`.
2. If it has a database: add its name to `SERVICE_DATABASES` in `infrastructure.yml`, add `<NAME>_DB_PASSWORD` there (under `x-service-secrets`) and to `.env.example`, then `docker compose down -v` so the init script runs again. Vault gets the new secret on its next start.
3. If it has an HTTP API: add a `location /api/<context>/` block to the Nginx template and the `<NAME>_URL` variable to the gateway in `services.yml`.
4. Logging: pass `LOKI_URL: http://loki:3100` to the service, log with the labels and fields below, and if `grafana/provisioning/alerting/error-rate.yml` has no rule for its name yet, add an error-rate rule for it there. Register `RequestLogMiddleware` after `CorrelationIdMiddleware` in its `Program.cs`, so it shows on the request panels (it needs a `TimeProvider` in the services).

## Logging and monitoring

Services log with NLog to Loki; Grafana shows the logs and raises alerts (`docs/TECHNICAL_REFERENCE.md` section 7). Inside the stack a service pushes to `http://loki:3100`; a service started with `dotnet run` pushes to `http://localhost:3100` (`LOKI_HOST_PORT`).

What the dashboard and alert rules expect from a service's log lines (the NLog config comes with the first service, #18):

| Where | Name | Value |
|---|---|---|
| Loki label | `app` | the service's compose name, e.g. `booking-svc` |
| Loki label | `server` | `${hostname}`, tells scaled instances apart |
| Loki label | `version` | `${assembly-version:type=Informational}` |
| JSON body | `level` | NLog's `${level}`: `Trace`, `Debug`, `Info`, `Warn`, `Error`, `Fatal` (any case) |
| JSON body | `message`, `CorrelationId`, event properties | the rendered message, the request's correlation ID, and properties such as `ReservationId` |

Only those three are labels: Loki indexes labels, so ids belong in the JSON body, where LogQL's `| json` reads them.

**Request panels and latency alert (#976).** Booking, Identity, Membership and Notification write one `RequestFinished` line per finished request, with the JSON fields `Method`, `Route`, `StatusCode` and `ElapsedMs` (`libs/FitLife.Correlation/RequestLogMiddleware.cs`). `Route` is the route template, never the path, so no id from a path is logged, and `/health` and `/health/live` write no line. The row "Requests (rate, errors, duration)" at the bottom of the FitLife logs dashboard reads those lines: requests per second, the share of 5xx answers and the p95 latency per service, filtered by the Service box only. `alerting/latency.yml` fires when Booking's p95 of the last minute has been over 2 seconds for 5 minutes (TO-BE-kontekst §5: Booking answers within 2 seconds at peak load). A minute without requests counts as OK and starts the 5 minutes again. The numbers come from log lines: there is no metrics store and no tracing, so the correlation ID is how one request is followed.

Grafana as code, in `grafana/provisioning/` (mounted at `/etc/grafana/provisioning`; Azure mounts the same files, one secret volume per folder, so the folders hold no subfolders, #277):

| File | What |
|---|---|
| `datasources/loki.yml` | The Loki datasource, uid `loki`. Its URL is `LOKI_URL` on the Grafana container: `http://loki:3100` here, `http://127.0.0.1:3100` in Azure. |
| `dashboards/fitlife.yml`, `dashboards/*.json` | Dashboards in the FitLife folder. **FitLife logs**: log lines by service and by level, errors by service, and the log lines themselves, filtered by service, level and CorrelationId; below them the request panels (#976). |
| `alerting/error-rate.yml` | One rule per service: more than 5 `Error`/`Fatal` lines in 5 minutes, for 2 minutes. No logs counts as OK. Notifications go to the group's e-mail contact point (`contact-points.yml`), one message per alert group per 4 hours (`notification-policies.yml`). Each rule's `runbook_url` is [`docs/RUNBOOK.md`](../../docs/RUNBOOK.md). |
| `alerting/latency.yml` | One rule: Booking's p95 latency over 2 seconds for 5 minutes (#976). Its `runbook_url` is [`docs/RUNBOOK.md`](../../docs/RUNBOOK.md). |
| `alerting/server-errors.yml` | One rule per API service (Booking, Identity, Membership, Notification): more than 5 % of its answers in 5 minutes were 5xx, for 5 minutes, and only with at least 20 requests in the window (#1149). It sees what error lines miss, such as a 503 because another service is down. It can't see a service that gets no requests, or one that is stopped and so logs nothing: Azure's liveness probes restart those, and in compose `docker compose ps` shows them. Its `runbook_url` is [`docs/RUNBOOK.md`](../../docs/RUNBOOK.md). |
| `alerting/contact-points.yml` | The group's receivers (#1151): `group-email`, e-mail to the addresses in `ALERT_EMAIL_ADDRESSES`, and `alert-mock`, the webhook that the acceptance check's test alert is routed to. |
| `alerting/notification-policies.yml` | Every alert goes to `group-email`, one message per alert group per 4 hours; an alert labelled `severity=test` goes to `alert-mock` (#1151). |

Provisioned dashboards and rules can't be saved from the Grafana UI. To change one, edit it in the UI, export the JSON (dashboard: Share → Export; rule: More → Export), put it in the file and open a PR. Grafana reloads dashboards within 30 seconds; datasources and alert rules on restart (`docker compose restart grafana`).

**Alerts go to the group's e-mail (#1151).** The group chose e-mail to the members' own addresses. Put your own address, or several comma-separated, in `ALERT_EMAIL_ADDRESSES` in your own `.env` (never committed); `.env.example` leaves it empty. Without it the stack still starts and alerts show only in Grafana: `monitoring.yml` gives Grafana the reserved, never-resolving address `alerts-not-configured@fitlife.invalid`, and compose has no SMTP server configured, so no mail leaves the machine. The notification policy sends one message per alert group per 4 hours (course M9.01), so an alert that keeps firing doesn't mail the group all day. `alert-mock` and its route exist for the acceptance check: it creates an always-firing rule labelled `severity=test`, and `alert-receiver.test.sh` checks that one such test alert reaches the compose `mock-server`.

Follow one request: the gateway returns its `X-Correlation-ID` in every response. Paste it into the CorrelationId box on the FitLife logs dashboard to see the request's lines from every service.

Loki keeps logs for 7 days (`loki/loki.yml`). The Loki image has no shell, so the Loki container has no healthcheck of its own; Grafana's healthcheck also requires Loki's `/ready`, so `up --wait` still waits for Loki.
