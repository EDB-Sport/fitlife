# Runbook: what to check and do when something fails

What to do when a Grafana alert fires, a service or its dependency is down, or a deploy fails. It is for the local compose stack and for the demo on Azure (ACI). Where they differ, the step says which.

**Who gets the alarm?** Nobody is paged. The only alerts are the six error-rate rules in `deploy/compose/grafana/provisioning/alerting/error-rate.yml`, Booking's latency rule in `latency.yml` and the four 5xx-share rules (Booking, Identity, Membership, Notification) in `server-errors.yml`. Training has no rule. Notifications go by e-mail to the addresses in `ALERT_EMAIL_ADDRESSES` (the `group-email` contact point, #1151), one message per alert group per 4 hours; without addresses in `.env` no mail leaves the machine (`deploy/compose/README.md`, "Alerts go to the group's e-mail"). A rule that fires also shows in Grafana under Alerting → Alert rules (folder FitLife). No rota exists. A service that is down fires **no** alert: the error rule counts `Error` and `Fatal` log lines, and the latency and 5xx rules read request lines. A service that logs nothing, or gets no requests, gives no data, which all of them treat as OK. Down is caught by the health probes instead (see "Service down").

**How fast?** Every rule is evaluated every minute. An error rule must hold for 2 minutes over a 5-minute window, so it fires 2 to 3 minutes after the sixth error line at the earliest. The latency rule and the 5xx rules must hold for 5 minutes. Measured: not tried yet.

A step marked **not tried yet** is written from the files, and no person has run it.

| Where | Compose (local, CI) | Azure (the demo) |
|---|---|---|
| Gateway | http://localhost:8080 | `https://edb-fitlife.switzerlandnorth.azurecontainer.io` |
| Grafana | http://localhost:8080/grafana/, log in with `GRAFANA_ADMIN_*` from `deploy/compose/.env` | `/grafana/` on the public URL, user `fitlife-admin`, password `GRAFANA_ADMIN_PASSWORD` |
| Status page | http://localhost:8080/ (one row per service with up or down, and a RabbitMQ queues section) | none (`DevTools` stays out of Azure) |
| A service's health | `curl -s -o /dev/null -w '%{http_code}\n' http://localhost:8080/api/<context>/health`, with `<context>` `booking`, `membership`, `identity`, `notification` or `training`; 200 is healthy | the same path on the public URL, except `training`, which is not deployed there |
| A crashed container | stays down: compose has no restart policy. `docker compose ps` shows it | restarts by itself (`restartPolicy: Always`); a failing liveness probe restarts it ([`deploy/azure/README.md`](../deploy/azure/README.md)) |

Compose commands run from `deploy/compose/` ([`deploy/compose/README.md`](../deploy/compose/README.md), "Start and stop").

## Error alert

An alert named `<service> error rate`: more than 5 `Error` or `Fatal` log lines from that service in 5 minutes.

- **How you see it:** Grafana → Alerting → Alert rules, state Firing. The alert's `runbook_url` is this section.
- **What members notice:** nothing, or failed requests for one feature. The service is still up.
- **What to do:**
  1. Open the FitLife logs dashboard (`/grafana/d/fitlife-logs`), pick the service and level Error.
  2. Take a `CorrelationId` from an error line and paste it into the CorrelationId box: it shows that request's lines from every service ([`deploy/compose/README.md`](../deploy/compose/README.md), "Logging and monitoring").
  3. If the cause is a dependency, go to its section below ("Membership down", "RabbitMQ down", "MongoDB down"). If it is a bug, open an issue with the CorrelationId and the log line.
- **Fixed when:** no new `Error` lines for 5 minutes and the rule is back to Normal.
- Tried: not tried yet (no alert has been fired on purpose).

## 5xx alert

`<service> 5xx share` (Booking, Identity, Membership or Notification): more than 5 % of that service's answers in the last 5 minutes were 5xx, for 5 minutes, and only with at least 20 requests in the window (`server-errors.yml`, #1149; the 5 % and the 20 are the group's choice, not numbers from the case).

- **How you see it:** Grafana → Alerting → Alert rules, state Firing; the 5xx share panel in the request row of the FitLife logs dashboard. The alert's `runbook_url` is this section.
- **What members notice:** failed requests, shown as the sentences in "Service down". It sees what the error rule misses: a 503 because another service is down may log no error line.
- **What to do:**
  1. On the dashboard, pick the service and read its `RequestFinished` lines with `StatusCode` 500 or higher; take a CorrelationId from one.
  2. A 503 often means a service it calls is down. For Booking: "Membership down", and "RabbitMQ down" for the events. If every service has 5xx, see "MongoDB down". Otherwise open an issue with the route and the CorrelationId.
- **Fixed when:** the share is under 5 % again and the rule is back to Normal after 5 minutes.
- Tried: not tried yet (no 5xx alert has been fired on purpose).

## Latency alert

`booking-svc p95 latency`: the p95 of Booking's answers in the last minute has been over 2 seconds for 5 minutes (`latency.yml`, #976; the case says Booking answers within 2 seconds at peak load).

- **How you see it:** Grafana → Alerting → Alert rules, state Firing; the request panels in the row "Requests (rate, errors, duration)" at the bottom of the FitLife logs dashboard show the p95 per service ([`deploy/compose/README.md`](../deploy/compose/README.md), "Logging and monitoring"). The alert's `runbook_url` is this section.
- **What members notice:** the class schedule and reservations answer slowly. Nothing is lost.
- **What to do:**
  1. On the request panels, pick `booking-svc` in the Service box and see whether the p95 rose with the request rate (load) or on its own.
  2. Read the `RequestFinished` lines of Booking (level Info, with `Route` and `ElapsedMs`) to see which route is slow, and follow a CorrelationId from one of them.
  3. If the slow route calls Membership, see "Membership down": Booking gives up on Membership in under 2 seconds. If every route is slow, see "MongoDB down". Otherwise open an issue with the route, the p95 and a CorrelationId.
- **Fixed when:** the p95 is under 2 seconds again and the rule is back to Normal after 5 minutes.
- Tried: not tried yet (no latency alert has been fired on purpose).

## Service down

A service answers no `/health`, or the gateway answers 502 for its route ("A route whose service isn't running answers 502", compose README, "The gateway").

- **Check RabbitMQ first when Booking or Notification answers 503:** both read events from RabbitMQ, and their `/health` fails while it is away, so they look down although the cause is RabbitMQ. Go to "RabbitMQ down" and do not stop the group (see below). Membership, Identity, Training, the portal and the gateway do not depend on RabbitMQ for `/health`.
- **Training** (#1109) holds the Træner's ledige tider (#1110), and only the staff page `/personale/kalender` calls it. When it is down that page shows "Vi kan ikke hente din kalender lige nu. Prøv igen om lidt." (`Components/Pages/Staff/StaffTexts.cs`), members notice nothing, and no alert fires. It is not deployed to Azure yet, so there `/api/training/` always answers 502; that is expected, not an outage.
- **How you see it:** the status page (compose) shows the row down; `docker compose ps`; the health URL above. In Azure the smoke test after a deploy, or the public URL answering 502 for a route. No alert (see the top).
- **What members notice:** pages that need the service show a sentence, never the service's text: "Vi kan ikke hente dit medlemskab lige nu. Prøv igen om lidt." (Membership), "Vi kan ikke hente holdene lige nu. Prøv igen om lidt." (Booking, on `/hold`) or "Det lykkedes ikke. Prøv igen om lidt." (in `src/MemberPortal.Web/`: `Components/Pages/Dashboard/MemberDashboard.razor.cs`, `Components/Pages/Booking/ClassSchedule.razor.cs` and `ErrorSentences.cs`).
- **What to do (compose):** `docker compose logs <service>` for why it stopped, then `docker compose start <service>`, or `docker compose up -d --wait` for all of them. After a code change add `--build`.
- **What to do (Azure):** nothing to start by hand: the group restarts a failing container itself. If a container other than Booking or Notification keeps failing (for those two, check RabbitMQ first), read its log lines in Grafana, then stop and start the whole group with the azure-power workflow ([`deploy/azure/README.md`](../deploy/azure/README.md), "Cost"). **That empties MongoDB** (see "How much can be lost").
- **Fixed when:** the health URL answers 200, and on the status page the row is up.
- Tried: `docker compose stop membership-svc` and `start` are run by CI (`tools/ci/api-tests.sh`, #979); the Azure steps and the other services: not tried yet.

## Membership down

Booking asks Membership over HTTP before a reservation, so this is the one outage that members see in the booking flow.

- **How you see it:** the Membership health URL does not answer 200; the status page row; errors from `booking-svc` and `member-portal` on the dashboard.
- **What members notice:** the class schedule (`/hold`) still answers, Booking's `/health` stays 200, and reserving answers 503 `MembershipUnavailable`, shown as "Vi kan ikke tjekke dit medlemskab lige nu. Prøv igen om lidt." Booking gives up in under 2 seconds (#991). `/mit-medlemskab` shows the generic sentence "Det lykkedes ikke. Prøv igen om lidt."
- **What to do:** as "Service down" for `membership-svc`. Booking needs no restart: once Membership is started, the same reservation answers 201 (CI checks it).
- **Fixed when:** the same reservation answers 201 again.
- Tried: CI does it, `api-tests` stops `membership-svc`, checks the three answers and the same reservation after the start (#979, `tools/ci/api-tests.sh`). A person has not: not tried yet.

## RabbitMQ down

- **How you see it:** the `/health` of **Booking and Notification** answers 503 while their `/health/live` answers 200. Both read events from RabbitMQ (Booking four, Notification nine) and each consumer adds a check to `/health` (`libs/FitLife.Messaging/RabbitMqConsumerHealthCheck.cs`, #303). In compose `docker compose ps` then shows `booking-svc` and `notification-svc` unhealthy and the rest healthy. Membership, Identity and the portal stay healthy. In Azure a failing liveness probe restarts a container, so Booking and Notification are probed on `/health/live` there (`liveEndpointServices` in `deploy/azure/modules/containers.bicep`) and are not restarted by this outage. Compose: the RabbitMQ management UI at http://localhost:15672 is part of the same container, so it is down too. A 503 from Booking or Notification is not a reason to restart them.
- **What members notice:** reserving and cancelling still work. Booking keeps each event with the class session and publishes it once RabbitMQ is back, so the notification (`ReservationMade`) arrives late, not never (#980). Pausing, cancelling and payments in Membership still work too, and Membership keeps its events the same way (#1032): `MembershipPaused`, `MembershipCancelled`, `MembershipCancellationWithdrawn`, `PaymentDeadlinePassed` and `PaymentFailed` wait with the membership and are published once RabbitMQ is back. Until then the member gets no notification of them, and Booking does not yet free the seats of a paused or cancelled member (#243, #244, #864).
- **What to do (compose):** `docker compose start rabbitmq`, wait for the `/health` of Booking and Notification to answer 200. They pick RabbitMQ up again on their own. CI checks Notification (`/health` returns to 200), Booking's kept event and Membership's kept `MembershipPaused`. An agent saw Booking's own `/health` return to 200 (see "Tried").
- **What to do (Azure):** the container restarts by itself (its probe is `rabbitmq-diagnostics`). If it does not, stop and start the group (azure-power), which empties MongoDB. The container has no volume in Azure, so queued events are not kept over a stop; whether a restart keeps them: not tried yet.
- **Fixed when:** the `/health` of both Booking and Notification answers 200, and a reservation made during the outage appears in the member's notification log.
- **Lost for good:** nothing in compose. Booking and Membership keep their events until RabbitMQ takes them, and each run that can't publish logs a Warning, "RabbitMQ didn't take <routing key> <id>; it stays saved and the next run publishes it". In Azure, events still in RabbitMQ's queue when its container stops are gone (see "What to do (Azure)").
- Tried: CI does the first half for Notification (`api-tests` stops `rabbitmq`: `/health` 503, `/health/live` 200, a seat reserved and a pause saved meanwhile, `/health` 200, the notification and the freed seat after the start; #698, #980, #1032). An agent ran the compose steps on a local stack built from `develop` on 2026-12-04, reserving a seat and pausing the membership during the outage: eight seconds after the start Booking, Membership and Notification answered `/health` 200, and the member's messages showed the reservation, the pause and the two seats the pause freed. An agent ran them again on `develop` on 2026-12-06, through the API, and nothing differed from this section. These two agent runs are the recorded run that #1148 asks for; their results are in the comments on PR #1172.

## MongoDB down

All five services keep their data in the one MongoDB container.

- **How you see it:** the `mongodb` container is not healthy (`docker compose ps`; in Azure its `mongosh` ping probe).
- **What members notice:** pages that read or save data fail with a sentence from above. Logging in fails too, because Identity keeps its accounts there.
- **What to do (compose):** `docker compose logs mongodb`. A MongoDB that will not start on a new Docker Desktop is the Linux kernel problem in the compose README ("MongoDB: one database per service": `MONGO_IMAGE=mongo:8.2` in `.env`). Otherwise `docker compose start mongodb`, then `docker compose up -d --wait`. **`docker compose down -v` deletes the data**: use it only when the data is meant to go.
- **What to do (Azure):** the container restarts by itself and keeps its data, because a restart keeps the `emptyDir` volume. A stop of the group does not (see below).
- **Fixed when:** the class schedule (`/hold`, Booking) shows classes and a log-in works (Identity). A 200 from `/health` is not proof: Booking, Membership, Notification and Training have no MongoDB check in `/health`.
- Tried: not tried yet.

## Failed deploy

A run of `deploy.yml` (Actions → deploy, started by hand from `main` with one approval) ends red.

- **How you see it:** the run in the Actions tab, or `gh run list --workflow deploy.yml`. Run `gh run view <run id>` first: its annotations name the failing step and its first error (`AGENTS.md`).
- **What members notice:** nothing, or the public URL does not answer: nothing stays up on its own, and the group stops itself 30 minutes after the deploy started, also when a step failed.
- **What to do:** find the step in "How a deploy runs" ([`deploy/azure/README.md`](../deploy/azure/README.md)):
  1. *Versions refused* (step 2): a service has no release tag, or an input is not `X.Y.Z`. Give the version in the run's inputs, or release first.
  2. *Approval, Azure login or subscription* (steps 1 and 3): no subscription in `AZURE_SUBSCRIPTION_IDS` is Enabled (the Azure for Students credit is used up), or the `production` approval did not come ("Which subscription").
  3. *what-if or create* (step 4): the Bicep or a parameter is wrong. `deploy-check` catches most of it on the PR; a fix goes through a PR.
  4. *Smoke test* (step 5): the run log shows which request failed. A payment provider mock address that is missing gives a warning in the log and a failing join ("Payment provider").
  Then run the workflow again (it needs one approval again). If the cause is the new release, roll back.
- **Fixed when:** the run is green, including the smoke test.
- Tried: not tried yet. Deploys run only on request since #653, and no failed run has been worked through with these steps.

## Rollback

Run `deploy` by hand with the previous release's versions: [`deploy/azure/README.md`](../deploy/azure/README.md), "How a deploy runs", **Rollback**. The steps are there and are not copied.

- **How you see it:** after a deploy the smoke test fails, or the demo is wrong and the previous release was right.
- **What members notice:** the demo is down during the run, then back on the old versions, with the demo data seeded again.
- **Fixed when:** the run with the old versions is green and the smoke test passes.
- Tried: **not tried yet.** #345 runs it once on a real release. Compose has no rollback: it builds the code that is checked out, so check out the previous commit and `docker compose up -d --wait --build` (also not tried yet).

## How much can be lost

| What | Compose | Azure |
|---|---|---|
| MongoDB (members, reservations, notifications) | on the volume `mongodb-data`. Kept by `docker compose down` and by a crash; **deleted** by `docker compose down -v` | on an `emptyDir` volume: kept by a container restart, **lost on every stop** (the 30-minute stop, the 12-hour sweep, azure-power, #650). Identity and Booking seed the demo data again on the next start |
| RabbitMQ (queued events) | volume `rabbitmq-data`, kept by `down` | no volume, no file share: gone after a stop |
| Vault | dev mode: in memory, written again from `.env` on every start | in memory, written again from the secure parameters on every start |
| Loki and Grafana | volumes `loki-data`, `grafana-data` | file shares of the same names, kept over a stop |
| Events Booking and Membership publish during a RabbitMQ outage | kept with the class session or the membership until RabbitMQ takes them (#980, #1032) | the same |

**Logs are kept for 7 days** (`retention_period: 168h` in `deploy/compose/loki/loki.yml`, the same file in Azure). After that a CorrelationId finds nothing.
