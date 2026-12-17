# FitLife Digital

A fitness-centre booking system built as an exam project: .NET 10 microservices, a Blazor member portal, MongoDB, RabbitMQ and an Nginx gateway, all running in Docker.

**Live site:** https://edb-fitlife.switzerlandnorth.azurecontainer.io

> This is a demo system. All accounts and passwords below are made-up test data.

## Demo logins

| Role | E-mail | Password |
|---|---|---|
| Medlem (member) | `medlem@fitlife.example` | `change-me-demo-medlem` |
| Træner (trainer) | `traener@fitlife.example` | `change-me-demo-traener` |
| Admin | `admin@fitlife.example` | `change-me-demo-admin` |

They work both on the live site and locally. You can also create your own member at **/bliv-medlem** (any e-mail, password of at least 8 characters).

## Run it locally

You only need **Docker** (Docker Desktop on Windows/Mac).

```bash
git clone https://github.com/EDB-Sport/fitlife.git
cd fitlife/deploy/compose
cp .env.example .env
docker compose up -d --wait --build
```

The first build takes a few minutes. When it finishes, open **http://localhost:8080**.

If the first run ends with `container ... is unhealthy`, just run `docker compose up -d --wait` again: on a cold first build Vault can start too slowly for the services.

- The local front page is a status page that shows each service and has one-click demo log-ins.
- Grafana (logs): http://localhost:8080/grafana/ with user `fitlife-admin`, password `change-me-grafana`
- Stop: `docker compose down` (add `-v` to wipe the data too)

To build the .NET code without Docker you need the .NET 10 SDK: run `dotnet build` and `dotnet test` from the repo root.

## Things to try in the portal

1. Open `/hold` to see the class schedule.
2. Log in as the Medlem, or sign up at `/bliv-medlem`, and press **Tilmeld** to book a class. Your bookings are on `/mine-hold`.
3. Manage your membership on `/mit-medlemskab` (pause, cancel, undo).
4. Log in as the Træner and open `/personale/hold` to schedule, move or cancel classes.
5. Log in as the Admin and open `/admin/konti` to give or take the Træner role.

## Test the API with Postman

All API calls go through the gateway: `http://localhost:8080` locally, or the live site URL.

### Option A: run the ready-made collections

1. In Postman, click **Import** and pick the files in `tests/postman/`:
   - a collection, e.g. `e2e/booking-flow.postman_collection.json`
   - the environments `environments/local.postman_environment.json` (your local stack) and `environments/azure.postman_environment.json` (the live site)
2. Pick **FitLife local** or **FitLife azure** in the environment dropdown at the top right.
3. Right-click the collection and choose **Run collection**. Every request has tests that show green or red.

Good collections to start with:

| Collection | What it does |
|---|---|
| `e2e/booking-flow` | log in, read the schedule, book a class, see it, cancel it |
| `e2e/waitlist-flow` | a full class, a waitlist, and the seat moving to the next member |
| `e2e/log-in-and-roles` | create an account, log in, Admin gives and takes the Træner role |
| `services/*` | one collection per service, with happy paths and error cases |

From the command line instead (needs Node.js):

```bash
npx newman run tests/postman/e2e/booking-flow.postman_collection.json -e tests/postman/environments/local.postman_environment.json
```

The gateway allows only 10 log-ins per minute, and the `services/*` collections log in many times. If you get `429 Too Many Requests`, wait a minute and run again. Locally you can lift the limit: set `LOGIN_RATE_BURST=100` in `deploy/compose/.env` and run `docker compose up -d --wait`.

### Option B: call the endpoints by hand

1. **Log in** to get a token:

   `POST http://localhost:8080/api/identity/tokens` with a raw JSON body:
   ```json
   { "email": "medlem@fitlife.example", "password": "change-me-demo-medlem" }
   ```
   Copy `accessToken` from the response.

2. **Use the token:** on the next requests, open the **Authorization** tab, choose **Bearer Token** and paste it.

3. **Try these:**

| Method | URL | Auth |
|---|---|---|
| `GET` | `/api/booking/class-sessions` | none |
| `POST` | `/api/membership/members` | Bearer (gives the logged-in account a membership) |
| `POST` | `/api/booking/class-sessions/{id}/reservations` | Bearer (book a seat; take `id` from the schedule) |
| `GET` | `/api/booking/reservations/mine` | Bearer |
| `DELETE` | `/api/booking/class-sessions/{id}/reservations/mine` | Bearer (cancel) |
| `GET` | `/api/membership/members/me` | Bearer |
| `POST` | `/api/identity/accounts` | none (sign up: `{ "email": "...", "password": "..." }`) |
| `GET` | `/api/identity/accounts` | Bearer, Admin only |

Without a token, or with the wrong role, you get `401` or `403`.

## Project layout

| Folder | What's in it |
|---|---|
| `src/` | the services: Booking, Membership, Identity, Notification, Training, the MCP server and the Blazor member portal |
| `tests/` | unit and integration tests (xUnit) and the Postman collections |
| `deploy/compose/` | the local Docker stack |
| `deploy/azure/` | the Azure deployment (Bicep) |
| `docs/` | architecture, ADRs, domain model and method |
