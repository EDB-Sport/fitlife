# Production on Azure: Bicep + Azure Container Instances

Production runs as one container group on Azure Container Instances (ACI), described in Bicep (`docs/TECHNICAL_REFERENCE.md` section 9a). It holds Booking, Membership, Identity (#371), NotificationService (#261, #554), TrainingService (#1341), the MCP server (#555) and the member portal, plus MongoDB, RabbitMQ and Vault (#23), and Loki and Grafana for the logs, Grafana at `/grafana/` (#277). Identity seeds the three demo accounts, one per role, so the public URL can be logged in to, and Booking seeds the demo class schedule (#386, see "Demo data" below). Other services and UIs join as they are released (#217).

```
internet --HTTPS 443--> nginx --/api/<context>/--> services  :5001-5004, 5006 --> mongodb  :27017
                               --/mcp-------------> mcp server     :5005           rabbitmq :5672
                               --everything else--> member portal  :5101           vault    :8200
                               --/grafana/--------> grafana        :3000 --> loki  :3100 <-- the services' log lines
```

| Container | Port inside the group | Notes |
|---|---|---|
| `nginx` | 443 (public), 80 | The same template as compose: `deploy/compose/nginx/default.conf.template`, mounted as a secret volume. On 443 it terminates TLS with a Let's Encrypt certificate for `edb-fitlife.switzerlandnorth.azurecontainer.io` from its own ACME module over TLS-ALPN-01 (ADR 013): `nginx/acme.conf.template` and `nginx/tls.listen.template` are mounted next to the gateway template, and the container's command loads the module. The ACME account key and the certificate are kept on the `acme-data` file share (#650: a new certificate on every start would hit Let's Encrypt's rate limit, so the share stays; see "Cost"). The directory is Let's Encrypt production, or the one the repository variable `ACME_DIRECTORY_URL` names (its staging directory for a first try). Only 443 is public: `http://` is not answered. :80 is the gateway inside the group, for the member portal, the MCP server and the probes. It limits log-in (`POST /api/identity/tokens`), the password change (`PUT /api/identity/accounts/me/password`, #1195) and the password reset (`POST /api/identity/password-reset` and `POST /api/identity/password-reset/confirm`, #1097) per client address and answers 429 above it (`LOGIN_RATE_LIMIT`, `LOGIN_RATE_BURST` in `modules/containers.bicep`); on 443 the address is the client's own; a caller inside the group may pass it in `X-Forwarded-For`, which is trusted only from 127.0.0.1 (#366). |
| `booking-svc`, `membership-svc`, `identity-svc`, `notification-svc`, `training-svc` | 5001, 5002, 5003, 5004, 5006 | One container per entry of `services` in `main.bicepparam`, with the settings of its block in `deploy/compose/services.yml` (`127.0.0.1` for the container names, `serviceSettings` in `modules/containers.bicep`). `booking-svc` gets `Seed__Enabled`, as in compose. `identity-svc` also gets `Seed__DemoAccounts` and the three demo passwords, which are secure parameters of their own (`DEMO_MEDLEM_PASSWORD`, `DEMO_TRAENER_PASSWORD`, `DEMO_ADMIN_PASSWORD`), not the values of `.env.example`. `notification-svc` consumes events from RabbitMQ and stores the notifications in MongoDB, and gets `Membership__BaseUrl` and `Training__BaseUrl` (#1118), as in compose. `training-svc` (#1341) gets `Membership__BaseUrl`, as in compose, and its database password from the secure parameter `trainingDbPassword` (`TRAINING_DB_PASSWORD`). `membership-svc` gets `PaymentProvider__BaseUrl`, `PaymentProvider__MockResponseName` and `MonthlyCharge__Enabled` when the deploy has a payment provider mock (see "Payment provider" below). Every service sends its log lines to `loki` (`Loki__Url`, `http://127.0.0.1:3100`), as in compose. |
| `mcp-server` | 5005 | The MCP server, on `/mcp`: one more entry of `services` (context `mcp`), with the settings of its compose block. A channel like the member portal, so no database and no Vault settings (`readsNoSecret` in `modules/containers.bicep`). `Gateway__BaseUrl` is Nginx in the group (`http://127.0.0.1:80`), through which it reads Booking's class schedule. |
| `member-portal` | 5101 | The Blazor UI. Only in the group once it has a release (`includeMemberPortal`, set when `UI_IMAGE_TAG` is). Until then Nginx answers 502 on `/` (#198). |
| `mongodb` | 27017 | One database and one user per service, created by the compose init script `deploy/compose/mongodb/init/01-service-users.js`. Data on the `emptyDir` volume `mongodb-data`, not on a file share (#650): a stop empties it (see "Cost"). |
| `rabbitmq` | 5672, 15672 | The management UI isn't routed through Nginx, so it's reachable only inside the group. |
| `loki` | 3100 | The log store (#277). Its config is the compose file `deploy/compose/loki/loki.yml` (a secret volume), its chunks and index are on the `loki-data` file share. The member portal sends its log lines here too. |
| `grafana` | 3000 | At `/grafana/` on the public URL, through Nginx (`GRAFANA_URL`). The settings of its block in `deploy/compose/monitoring.yml`, with `LOKI_URL` `http://127.0.0.1:3100` and `GF_SERVER_ROOT_URL` the public address. Its provisioning (the Loki datasource, the FitLife logs dashboard, the alert rules, and their contact points and notification policy, #61, #1151) is the compose files in `deploy/compose/grafana/provisioning/`, one secret volume per folder, as a secret volume holds no subfolders. It gets the compose default `ALERT_EMAIL_ADDRESSES`, the reserved `alerts-not-configured@fitlife.invalid`, because Azure has no group address yet (#1151): the contact point provisions and alerts stay in Grafana. Its database is on the `grafana-data` file share. The admin is `fitlife-admin` with the secret `GRAFANA_ADMIN_PASSWORD`; Grafana sets that password only when it creates its database, so after a change of the secret, empty the share or change the password in Grafana. |
| `vault` | 8200 (on 127.0.0.1) | Dev mode, set up by the compose scripts `deploy/compose/vault/start.sh` and `seed.sh`: seeded from the secure parameters on every start, ready only once seeded. See "Vault in production" below. |

Containers in a group share `localhost`, so each one listens on its own port (`ASPNETCORE_HTTP_PORTS`), and Nginx reaches them at `http://127.0.0.1:<port>`. The ports are set in `modules/containers.bicep`. A further service is one more entry in `services` (`main.bicepparam`), with its port in `servicePorts` and its settings in `serviceSettings`.

Every container has `restartPolicy: Always` and a liveness and a readiness probe; a failing liveness probe restarts the container.

| Containers | Liveness | Readiness |
|---|---|---|
| A service that maps `/health/live`: `booking-svc`, `membership-svc`, `notification-svc` | `/health/live` | `/health` |
| Nginx, the member portal and the other services (`identity-svc`, `training-svc`, `mcp-server`) | `/health` | `/health` |
| Loki, Grafana | `/ready`, `/grafana/api/health` | the same |
| MongoDB, RabbitMQ and Vault | a command | a command (`mongosh` ping, `rabbitmq-diagnostics`, `vault status`) |

`/health` runs every check, and for a service that reads from RabbitMQ it is unhealthy while RabbitMQ is away. `/health/live` runs no dependency check, so a RabbitMQ outage doesn't restart the container (#303, #697); Membership maps it too, as its job publishes the events it saved during an outage once RabbitMQ is back (#1032). A service that starts reading from RabbitMQ maps `/health/live` and moves its liveness probe there; `topology.test.sh` fails until it does, and also while a service that maps it has its liveness on `/health`.

### Demo data

Azure seeds the same demo data as compose, so the public URL isn't empty (decision on #217). Identity seeds the three demo accounts (`Seed__DemoAccounts`, #237). Booking seeds the demo class schedule (`Seed__Enabled`, #255): the centres "FitLife Center 1" to "6", three class types, and two class sessions per centre and day for the next 4 weeks, so `/hold` has class sessions to reserve, a few of them full with a waitlist (#1107). Booking's `/health` is unhealthy until the seed has finished.

The seed runs every time `booking-svc` starts. After a container restart it tops the schedule up to 4 weeks from its own start and keeps what is stored, reservations included. A stop empties MongoDB (#650, see "Cost"), so a redeploy or a start with azure-power seeds the demo data from scratch. The demo data is made up (FitLife is fictional), and nothing in it is a real person: the public URL is open to anyone.

### Payment provider

The payment provider is outside FitLife Digital, so a Postman Mock Server stands in for it in Azure (#762). Its address is not in any file: `deploy.yml` passes the repository variable `PAYMENT_PROVIDER_MOCK_URL` to `main.bicepparam` (`paymentProviderBaseUrl`). With it, `membership-svc` gets `PaymentProvider__BaseUrl`, `MonthlyCharge__Enabled` (the monthly charge, Opkrævning) and `PaymentProvider__MockResponseName` set to `charge-approved`, the saved example Membership asks the mock for: without it the Postman Mock Server answers `provider-error`. Without the address, the group gets none of the three, so a join (`POST /api/membership/members`) fails, nothing is charged monthly, and the deploy's run log has a warning. How to create the mock: [`tests/postman/README.md`](../../tests/postman/README.md), "Mock server: payment provider".

### CPU and memory

A container group has a limit per region: 4 vCPU and 16 GB for Linux containers in `switzerlandnorth`. `topology.test.sh` adds up the requests and fails above it.

| | vCPU | GB |
|---|---|---|
| Before #1341: Caddy, Nginx, Vault (0.25 / 0.3 each, because ACI takes memory in 0.1 GB steps), Booking, Membership, Identity, NotificationService, MCP server, member portal, Loki, Grafana (0.25 / 0.5 each), RabbitMQ (0.25 / 0.5), MongoDB (0.5 / 1.0) | 3.5 | 6.4 |
| TrainingService (#1341, 0.25 / 0.5) | +0.25 | +0.5 |
| Caddy removed (#1392, ADR 013: Nginx terminates TLS itself, 0.25 / 0.3) | −0.25 | −0.3 |
| Today. While the member portal isn't released, 0.25 vCPU and 0.5 GB less | 3.5 | 6.6 |

That fits in one group. Two more containers of 0.25 vCPU fill the 4 vCPU exactly; beyond that, split it into a second group (section 9a).

### Vault in production

Vault runs in dev mode here too, so its secrets live in memory only and are written again from the secure parameters on every start. For the report: a real production setup would run Vault with storage, TLS, auto-unseal and one policy per service, or use Azure Key Vault with each container's managed identity (`deploy/compose/README.md`, "Vault").

## Files

| File | What |
|---|---|
| `main.bicep` | Entry point (resource group scope). Outputs `publicUrl`. |
| `modules/storage.bicep` | Storage account and Azure Files shares: `acme-data`, `loki-data` and `grafana-data` (the names come from `main.bicep`). |
| `modules/containers.bicep` | The container group, probes and volumes. |
| `topology.test.sh` | Offline check of the compiled template: containers, the one public port, the probes and their paths, CPU and memory, secrets as `secureValue`, file shares (none for MongoDB, RabbitMQ or Vault, #650), the scripts shared with compose, each service's port and settings against its compose block (the MCP server's too, without Vault settings), TrainingService on port 5006 with its database user (`SERVICE_DATABASES` as in compose, #1341), when the member portal is in the group, the demo passwords, Booking's seed setting, the member portal's gateway address, and Loki and Grafana: their ports, probes, shares, the compose config and provisioning files byte for byte, Grafana's compose settings and its secure admin password (#277), and Membership's payment provider settings with and without the mock's address (#762). |
| `main.bicepparam` | Production values: region, DNS label, the services with their image names, and the member portal. Secrets, released versions and the payment provider mock's address come from environment variables. |
| `nginx/acme.conf.template`, `nginx/tls.listen.template` | Azure's TLS for the gateway (ADR 013): the ACME issuer, and the 443 listener the gateway template includes. Mounted next to it as a secret volume. |
| `acme-tls.test.sh` | Local check with Pebble, Let's Encrypt's test server (`acme-check/compose.yaml`): `nginx -t` on both template sets, a certificate over TLS-ALPN-01 on 443 while :80 stays plain HTTP, and the same certificate after a restart. Needs Docker. |
| `budget.bicep` | The monthly cost alert on a subscription. Run by a person, once per Enabled subscription ("One-time setup", step 6). |
| `bicepconfig.json` | Every linter rule at `error`. |

Image versions are pinned, never `latest`.

## How a deploy runs

`.github/workflows/deploy.yml` starts only by `workflow_dispatch`, from `main` and with one approval on the GitHub environment `production` (#651): Actions → deploy → Run workflow from `main`, or `gh workflow run deploy.yml --ref main` (an agent can start it too). A release no longer starts a deploy (#653). It:

1. waits for one approval on the GitHub environment `production`
2. picks each image's version from its newest release tag (`bookingservice/vX.Y.Z`, `membershipservice/vX.Y.Z`, `identityservice/vX.Y.Z`, `memberportal/vX.Y.Z`, `notificationservice/vX.Y.Z`, `mcpserver/vX.Y.Z`, `trainingservice/vX.Y.Z`) with `tools/ci/deploy-versions.sh`, and refuses anything that isn't `X.Y.Z`, or Booking, Membership, Identity, NotificationService, the MCP server or TrainingService without a release. Without a `memberportal/v*` tag it deploys without the member portal, and the smoke test skips the portal's checks. Until the portal is released, `/` answers 502: Nginx still routes it to the portal, which isn't in the group
3. logs in to Azure with OpenID Connect (no stored client secret)
4. prints `az deployment group what-if`, then runs `az deployment group create`
5. waits for HTTPS, then runs the Newman smoke test `tests/postman/smoke/thin-slice.postman_collection.json`: the health of each service through the gateway (`/api/training/health` too, #1341), the MCP server's tool list (`POST /mcp` with the JSON-RPC `tools/list`, which needs no log-in; it must list `list_class_sessions`, #555), a log-in as the Medlem demo account (`POST /api/identity/tokens`, a token with the role Medlem), and one data request: Booking's class schedule (`GET /api/booking/class-sessions`, not empty), which fails when Booking can't reach MongoDB (#519)
6. stops the container group 30 minutes after step 1, also when an earlier step failed, and says so in the run log (`tools/ci/azure-stop-plan.sh wait`)

**Rollback:** run the workflow by hand (Actions → deploy → Run workflow) with the previous release's versions in `booking_tag`, `membership_tag`, `identity_tag`, `ui_tag`, `notification_tag`, `mcp_tag` and `training_tag`. An empty one means that image's newest release (for `ui_tag`: or no member portal in the group while it has no release).

**Which subscription** (#654): the first one whose state is `Enabled` in the repository variable `AZURE_SUBSCRIPTION_IDS` (comma-separated, preferred first; an Azure for Students subscription whose credit is used up is `Disabled`, one whose 12 months are over is `Warned` and read-only) whose own deploy identity logs in (#1387), in the resource group in the repository variable `AZURE_RESOURCE_GROUP`. The inputs `subscription_id` and `resource_group` override them for one run; azure-power takes the same inputs. The run log names the subscription it used (`tools/ci/azure-subscription.sh`).

**Milestone acceptance run** (#694): Actions → milestone-acceptance → Run workflow from `main`, or `gh workflow run milestone-acceptance.yml --ref main -f ref=develop -f collections=all`; after one approval it does the deploy above with the commit in `ref` and runs the collections in `tests/postman/e2e/` after the smoke test.
**Evidence:** the run's link. Its summary page lists each collection that ran and its result, and the artifact `newman-e2e` has the reports.

## From your own machine

A deploy starts only by `workflow_dispatch`, with the `production` approval, and a release no longer starts one (#653); this is the by-hand alternative to that workflow, e.g. if GitHub Actions is unavailable (then CI can't deploy or run the smoke test; record it as a deviation). Log in with `az login` first. The workflow's 30-minute stop isn't part of it: stop the group yourself after the demo ("Cost" has the commands); the 12-hour sweep is the backstop.

```bash
export DOCKERHUB_USERNAME=<user> DOCKERHUB_PULL_TOKEN=<read-only token> UI_IMAGE_TAG=0.1.0
export BOOKING_IMAGE_TAG=0.1.0 MEMBERSHIP_IMAGE_TAG=0.1.0 IDENTITY_IMAGE_TAG=0.1.0 NOTIFICATION_IMAGE_TAG=0.1.0
export MCP_IMAGE_TAG=0.1.0 TRAINING_IMAGE_TAG=0.1.0
```

Leave `UI_IMAGE_TAG` unset to deploy without the member portal.

Set `PAYMENT_PROVIDER_MOCK_URL` to the payment provider's mock server ("Payment provider" above). Without it Membership can't charge.

```bash
export PAYMENT_PROVIDER_MOCK_URL=https://<id>.mock.pstmn.io
```

and the secrets, with the same names as in `deploy/compose/.env` (`MONGO_ROOT_PASSWORD`, `BOOKING_DB_PASSWORD`, `MEMBERSHIP_DB_PASSWORD`, `IDENTITY_DB_PASSWORD`, `NOTIFICATION_DB_PASSWORD`, `TRAINING_DB_PASSWORD`, `RABBITMQ_PASSWORD`, `VAULT_DEV_ROOT_TOKEN`, `JWT_SIGNING_KEY`, `DEMO_MEDLEM_PASSWORD`, `DEMO_TRAENER_PASSWORD`, `DEMO_ADMIN_PASSWORD`, `GRAFANA_ADMIN_PASSWORD`), but with production values, and the Gmail account's `SMTP_USERNAME` and app password `SMTP_PASSWORD` (#1285, ADR 012), which `.env` doesn't have because compose mails Mailpit.

```bash
az deployment group what-if --resource-group rg-fitlife-prod --parameters deploy/azure/main.bicepparam
```

```bash
az deployment group create --resource-group rg-fitlife-prod --parameters deploy/azure/main.bicepparam
```

Check without Azure: `az bicep build --file deploy/azure/main.bicep`, `az bicep lint --file deploy/azure/main.bicep` and `deploy/azure/topology.test.sh`.

## One-time setup (a person, in Azure and GitHub)

1. Register `Microsoft.ContainerInstance` once in each subscription a deploy may use (#658, #659). Register `Microsoft.Storage` only while a share is still used: the deploy creates the `acme-data`, `loki-data` and `grafana-data` shares, so it is needed today, and it isn't if those shares ever go.
2. In each of them, create the resource group `rg-fitlife-prod` in `switzerlandnorth` (the region in `main.bicepparam`; change both if the subscription's policy doesn't allow it).
3. Create the user-assigned managed identity `fitlife-github-deploy` in `rg-fitlife-prod`. The tenant doesn't allow app registrations (`allowedToCreateApps` is `false`; ADR 002, "App registration check"). Give it a federated credential: issuer `https://token.actions.githubusercontent.com`, subject `repo:EDB-Sport@324029458/fitlife@1468529150:environment:production` (the repo uses GitHub's immutable subject, which names the org and repo by ID), audience `api://AzureADTokenExchange`. Give it **Contributor** on `rg-fitlife-prod` in its own subscription. Do this in **each** subscription a deploy may use: each has its own identity (#1387), so a subscription that turns Warned, Disabled or is deleted, with the identities in it, can't block the log-in to the others. Map each subscription to its identity's client ID (`az identity show -g rg-fitlife-prod -n fitlife-github-deploy --query clientId -o tsv`) in the `production` environment variable `AZURE_CLIENT_IDS`: `<subscription id>=<client id>`, comma-separated. A subscription with no entry there is skipped (`tools/ci/azure-login.sh`).
4. Create the GitHub environment `production` with required reviewers and deployment branch `main`, the environment variable `AZURE_CLIENT_IDS` (step 3), and these environment secrets: `AZURE_TENANT_ID`, `DOCKERHUB_USERNAME`, `DOCKERHUB_PULL_TOKEN` (a Docker Hub access token with read-only scope), and the secrets `MONGO_ROOT_PASSWORD`, `BOOKING_DB_PASSWORD`, `MEMBERSHIP_DB_PASSWORD`, `IDENTITY_DB_PASSWORD`, `NOTIFICATION_DB_PASSWORD`, `TRAINING_DB_PASSWORD` (set 2026-12-09, #1341), `RABBITMQ_PASSWORD`, `VAULT_DEV_ROOT_TOKEN`, `JWT_SIGNING_KEY` (at least 32 characters) and the three demo accounts' passwords `DEMO_MEDLEM_PASSWORD`, `DEMO_TRAENER_PASSWORD` and `DEMO_ADMIN_PASSWORD`, and Grafana's admin password `GRAFANA_ADMIN_PASSWORD` (#277), and `SMTP_PASSWORD`, the app password of the group's Gmail account (#1285, [ADR 012](../../docs/adr/012-mail-provider.md)), with the environment variable `SMTP_USERNAME`, the account's address. Identity sends the Nulstillingslink mail through `smtp.gmail.com` with them; Vault gets the password and seeds it as `Smtp:Password` of `secret/identity-svc`. Generate each with e.g. `openssl rand -base64 32`; never reuse the made-up values from `.env.example`. The public URL is open to anyone, so the demo passwords must not be the ones in `.env.example`, which is public in the repo. Keep them where the group keeps its passwords, so the presenters can log in.
5. Create the payment provider's mock server, unless it exists, and set the repository variable `PAYMENT_PROVIDER_MOCK_URL` ([`tests/postman/README.md`](../../tests/postman/README.md), "Mock server: payment provider").
6. Create the budget alert once in each Enabled subscription of `AZURE_SUBSCRIPTION_IDS` (#655): `az deployment sub create --subscription <id> --location switzerlandnorth --template-file deploy/azure/budget.bicep --parameters amount=<amount> contactEmails='["<address>"]'`. The amount is the subscription's credit minus a margin, in its billing currency: for Azure for Students (100 USD of credit, about 640 DKK) that is `amount=600` in DKK or `amount=90` in USD. It has no default, so a run that forgets it fails instead of creating a too small budget. The alerts are the owner's limits: actual 10, 25, 50 and 90 %, and forecast 100 %, all to the addresses passed at run time (none is committed). Never run it for a Disabled subscription: Azure answers `ReadOnlyDisabledSubscription`, and the old `fitlife-monthly` budget there can't be changed. A budget only sends mail; the subscription's spending limit is what stops resources.

## Cost

ACI bills per vCPU-second and GB-second while the group runs. With every container in it, the group requests 3.5 vCPU and 6.6 GB in total today, 3.25 vCPU and 6.1 GB without the member portal (see "CPU and memory").

**What staying up cost.** The first deployment ran around the clock, and its bill is the measure of 24/7 use: 127.5 DKK over three days (25–27 November 2026), including 60.9 and 51.7 DKK on the two full days. 41.9 DKK of that was ACI compute (vCPU and memory) and about 85.7 DKK was Azure Files I/O; the write operations alone were 71.5 DKK, the biggest single meter. One Azure for Students subscription carries a credit of 100 USD, about 640 DKK, and Azure disables it when the credit is used up or expires: at the measured 24/7 rate the credit lasts about 10 to 12 days. That is why the group no longer runs on its own (#651, below) and why MongoDB was moved off the share (#650).

**What a demo costs.** An estimate scaled from that bill: its 41.9 DKK of compute over about 2.5 days at 2.25 vCPU and 3.4 GB, scaled to today's group (3.5 vCPU, 6.6 GB), gives about 1.1 DKK per hour of ACI compute, so a 30-minute deploy is about 0.55 DKK, under 0.1% of the 640 DKK credit; the credit buys about 580 running hours, over 1,000 half-hour demos. It is compute only: `loki-data` and `grafana-data` still bill write operations while the group runs (MongoDB no longer does, #650), so the real figure is a little higher, and no deploy has run with MongoDB off the share yet to measure the rest.

**The demo's data is lost on every stop** (#650, owner's decision on `research/2026-11-28-azure-costs.md` A3). MongoDB, which holds the services' databases, keeps its data on an `emptyDir` volume rather than an Azure Files share (#650); the volume lives as long as the group: a container restart keeps it, a stop (the 30-minute stop, the sweep, azure-power) empties it. Write operations on the Azure Files share were the biggest cost of the deployment, more than the compute. RabbitMQ and Vault keep no state on a share either: both run in memory, and `vault/seed.sh` writes the secrets again on every start. On the next start MongoDB runs `deploy/compose/mongodb/init/01-service-users.js` again (one database and user per service), and the services seed the demo data themselves, as in compose: Identity the three demo accounts, Booking the demo class schedule (see "Demo data"). Members, reservations and notifications made on the public URL are gone after a stop. Nginx's ACME module keeps its account key and certificate on `acme-data` (ADR 013), because a new certificate on every start would hit Let's Encrypt's rate limit (#650); Loki's and Grafana's data stay on `loki-data` and `grafana-data`. A deployment made before #650 still has a `mongodb-data` share, as a deploy doesn't delete resources the Bicep no longer names: delete it once with `az storage share-rm delete --resource-group rg-fitlife-prod --storage-account <account> --name mongodb-data`. In the same way, a deployment made before #1392 still has the `caddy-data` share of the removed Caddy sidecar: delete it once with `az storage share-rm delete --resource-group rg-fitlife-prod --storage-account <account> --name caddy-data`.

Nothing stays up on its own (#651, owner's decision on `research/2026-11-28-azure-costs.md` A5 and A6):

- **Every deploy stops itself 30 minutes after it started.** The stop is the deploy job's last step, so it needs no second approval; the job's timeout is 50 minutes. Check one real run's timing on the first deploy on a live subscription: the health wait and the smoke test must fit in the 30 minutes.
- **A sweep every 12 hours** (`.github/workflows/azure-sweep.yml`, 00:17 and 12:17 UTC, or Actions → azure-sweep → Run workflow) stops the group if it is running, unless a deploy finished less than 30 minutes ago: that deploy's own stop comes first. It checks the group in `AZURE_RESOURCE_GROUP` in **every** subscription of the repository variable `AZURE_SUBSCRIPTION_IDS` that can still run resources (#918): Enabled, and also Warned or PastDue, as a subscription a deploy picked while Enabled may turn so with the group still running. A deploy can land in any Enabled one (#654). The run log names each subscription and its decision. A Disabled or Deleted subscription, or one the sweep identity can't see, is named and skipped. The loop is `tools/ci/azure-sweep.sh`, the decision for each `tools/ci/azure-stop-plan.sh sweep`.
- **To show the PoC for longer** (a meeting, the exam), start it with azure-power below and stop it after; the sweep stops it at the next 00:17 or 12:17 UTC at the latest.

**Set up once, by a person, for the sweep** (done 2026-12-01 for the two Enabled subscriptions, #918): it can't use the `production` environment, which waits for an approval and allows only `main`, while a schedule runs on `develop`. The GitHub environment `azure-sweep` has no required reviewers, deployment branch `develop`, the secret `AZURE_TENANT_ID`, and the variable `AZURE_CLIENT_IDS` (`<subscription id>=<client id>`, comma-separated, as in `production`, but with the sweep identities); the subscriptions come from `AZURE_SUBSCRIPTION_IDS`, so it needs no `AZURE_SUBSCRIPTION_ID` secret. **Each subscription has its own sweep identity** (#1387): the user-assigned managed identity `fitlife-github-sweep` in its `rg-fitlife-prod` (app registrations aren't allowed in the tenant), with a federated credential for subject `repo:EDB-Sport@324029458/fitlife@1468529150:environment:azure-sweep`, and a custom role `FitLife container group sweeper` (in a later subscription `FitLife container group sweeper (<first 8 of its id>)`, as a role definition is named once per tenant) on that resource group: it can only read the resource group, the container group and the deployments, and stop the group (`Microsoft.Resources/subscriptions/resourceGroups/read`, `Microsoft.ContainerInstance/containerGroups/read`, `Microsoft.ContainerInstance/containerGroups/stop/action`, `Microsoft.Resources/deployments/read`), not Contributor. **A subscription added to `AZURE_SUBSCRIPTION_IDS` needs its own sweep identity, role and `AZURE_CLIENT_IDS` entry too**, or the sweep names it and skips it. A subscription whose identity can't log in is named and skipped, and the run stays green while another subscription was checked.

Start and stop the group from GitHub: Actions → azure-power → Run workflow, with `action` `start` or `stop`. Run it from `main` (the `production` environment allows only that branch), and one group member approves every run on that environment, so the run log records when the PoC was up. A start waits until `/health` answers over HTTPS, the same wait as a deploy. With Azure CLI rights you can also stop it from a terminal: `az container stop --resource-group rg-fitlife-prod --name fitlife`.

**Teardown:** to remove the deployment, select the subscription the deploy ran in (the run log names it; `az account set --subscription <id>`) and delete the resource group: `az group delete --name rg-fitlife-prod`. The container group and the storage account with its shares go with it; the budget alert, if created ("One-time setup", step 6), is on the subscription, so it stays (delete it in Cost Management if the subscription is no longer used), and a later deploy needs the resource group again ("One-time setup", step 2). Not run for this change: the old subscription is disabled (credit out), and no deploy has run on the live subscriptions yet, so there was nothing to tear down.
