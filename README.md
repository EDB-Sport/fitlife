# FitLife Digital

Proof of concept for FitLife Digital: .NET 10 microservices with lightweight Blazor user interfaces, run in Docker (Compose locally and in CI, Azure Container Instances in production).

**Running:** https://edb-fitlife.switzerlandnorth.azurecontainer.io (production on Azure Container Instances, deployed by `deploy.yml`, see [`deploy/azure/README.md`](deploy/azure/README.md)).

## Start here

| Document | What it is |
|---|---|
| [`docs/METHODOLOGY.md`](docs/METHODOLOGY.md) | How we work: issues, Git Flow, TDD, review, CI. **Read this first.** |
| [`docs/PR_RULES.md`](docs/PR_RULES.md) | The PR rules in short. CI checks the PR description. |
| [`GLOSSARY.md`](GLOSSARY.md) | The ubiquitous language. Names in code, tests and issues come from here. |
| [`docs/domain/CONTEXT-MAP.md`](docs/domain/CONTEXT-MAP.md) | Bounded contexts and how they relate (a group decision) |
| [`docs/architecture/deployment.md`](docs/architecture/deployment.md) | Where everything runs: the compose stack, the gateway, one database per service, and what travels between them |
| [`docs/TECHNICAL_REFERENCE.md`](docs/TECHNICAL_REFERENCE.md) | What is built, and why: the build rules, tests, CI, deployment |
| [`docs/RUNBOOK.md`](docs/RUNBOOK.md) | What to check and do when an alert fires, a service or dependency is down, or a deploy fails |
| [`docs/adr/`](docs/adr/) | Architecture Decision Records |
| [`docs/templates/`](docs/templates/) | The template for a service's `CONTEXT.md` |

## Run the demo

Start the PoC on your own machine and walk through the main flow in the member portal. It needs Docker. Every step below works on `develop`.

**1. Start the stack.** From the repo root, generate the feature status the status page shows (it needs `gh` and `jq`), then start the stack from `deploy/compose/`. More, such as stopping it and running one service from the IDE, is under [Start and stop](deploy/compose/README.md#start-and-stop).

```bash
tools/dev/feature-status.sh
cd deploy/compose
cp .env.example .env
docker compose up -d --wait --build
```

The first `--build` takes a few minutes. Without `--build`, `up` reuses the `fitlife/*:local` images it already has, which may be older than your code. If you already have a `.env` from earlier, compare it with `.env.example`: `up` stops with "required variable … is missing a value" for a key that was added since. MongoDB creates its databases only on an empty volume, so after a change of `SERVICE_DATABASES`, run `docker compose down -v` first.

The portal is at http://localhost:8080 through the gateway. In the local stack, `/` is the status page, which shows every service up or down. A logged-in member's own overview is at `/overblik`.

**2. The demo accounts.** Identity seeds one account per role: `medlem@fitlife.example` (Medlem), `traener@fitlife.example` (Træner) and `admin@fitlife.example` (Admin). Their passwords are `DEMO_MEDLEM_PASSWORD`, `DEMO_TRAENER_PASSWORD` and `DEMO_ADMIN_PASSWORD` in `deploy/compose/.env`. In the local stack the status page at `/` also has "Log ind som demo-Træner" and "Log ind som demo-Admin", which log you in without typing the password. The demo Medlem exists in Identity only and has no membership until it joins, and only an active membership may book. Træner and Admin are members too, with a free Personalemedlemskab they get at their first visit, so they may book like any Medlem (#1140). The walk-through signs up new members, and uses the Træner and Admin accounts for the staff steps.

| Demo role | In the portal | Through `/mcp` |
|---|---|---|
| Medlem | `/hold`, `/mine-hold`, `/mit-medlemskab`, `/overblik`: sign up for a hold, cancel, join and leave a waitlist; pause, end the pause, cancel the membership and take the cancellation back, "Betal nu" | `list_class_sessions` and the five member tools |
| Træner | `/personale/hold` (schedule, move and cancel a class session) and `/personale/beskeder` (Notifikationslog), and as a member (#1140) the Medlem pages, without "Betal nu" or cancelling the free membership | `list_class_sessions` and the five member tools |
| Admin | everything Træner may, and `/admin/konti` ("Giv træner", "Fjern træner") | `list_class_sessions` and the five member tools |

Who may call which endpoint or open which page is in [`docs/domain/ACCESS.md`](docs/domain/ACCESS.md).

**3. The main flow: a waitlist seat.** Member A waits for a seat on a full class session, member B cancels, and A gets the seat by itself.

1. Open `/hold` without logging in. You see the class schedule by day, with the free seats of each class session, and "Log ind for at tilmelde dig".
2. Sign up member A at `/bliv-medlem` with a name, an e-mail address and a password of at least 8 characters. You are logged in as a member with an active membership and land on Mit overblik (`/overblik`).
3. On `/hold`, press "Tilmeld" on a class session. You see "Du har en plads på holdet."
4. Open `/mine-hold`. The reservation is listed with its class type, centre and start. Press "Afmeld": you see "Din tilmelding er afmeldt." and the list is empty.
5. A waitlist needs a full class session. Log out ("Log ud"), log in as the Træner, and on `/personale/hold` ("Planlæg hold") schedule a class session a few days ahead with 1 seat ("Holdet er planlagt."). Log out, sign up member B at `/bliv-medlem`, and book that class session on `/hold`. Its row now says "Fuldt hold".
6. Log out, and log in again at `/log-ind` as member A. On `/hold` the full class session has "Skriv på venteliste". Press it: "Du står på ventelisten som nummer 1." `/mine-hold` shows the waitlist entry with its position.
7. Log out, log in at `/log-ind` as member B, and press "Afmeld" on `/mine-hold`: "Din tilmelding er afmeldt." Log out, log in as member A: `/mine-hold` now lists the reservation as "Tilmeldt", and the waitlist is empty.
8. Log out, log in as the Træner, and open "Notifikationslog" (`/personale/beskeder`). Choose a member by e-mail address and press "Vis notifikationer". A's log shows "Du har fået en plads fra ventelisten på holdet den … Kan du ikke komme, så afmeld dig, så pladsen går videre." for the seat A got from the waitlist, and B's log shows "Din booking på holdet den … er afmeldt."

**4. The membership flows.** Log in as a member you signed up (member B is done booking) and open `/mit-medlemskab` ("Mit medlemskab"). It shows the membership type, the start date and the status, "Aktiv".

1. Pause: pick "Pause fra" and "Pause til" and press "Sæt på pause": "Dit medlemskab er sat på pause." and the period is shown.
2. End the pause: press "Afslut pause": "Din pause er afsluttet."
3. Cancel: press "Opsig medlemskab", read the question and press "Bekræft opsigelse": "Dit medlemskab er opsagt. Sidste træningsdag er …", and the status is "Opsagt".
4. Take it back: press "Træk opsigelsen tilbage", read the question and press "Bekræft": "Din opsigelse er trukket tilbage.", the status is "Aktiv" again and the last training day is gone (#1292).
5. Betaling mangler: sign up a third member at `/bliv-medlem` with "Lokal test: afvis den første betaling" ticked (compose only, see [Mock server](deploy/compose/README.md#mock-server)). `/mit-medlemskab` shows the status "Betaling mangler" and "Betal nu". Press it: "Din betaling er modtaget." and the status is "Aktiv".

**5. Staff: move and cancel a class session.** Schedule a class session as in step 3.5, and book it as a member. Then, as the Træner on `/personale/hold`:

1. Move it: change its "Ny starttid" and press "Flyt": "Holdets starttid er flyttet." The member keeps the reservation (the row still shows "0 af 1"), and the member's Notifikationslog gets "Dit hold er flyttet til den … Din booking gælder stadig, og du kan frit afmelde den."
2. Cancel it: press "Aflys": "Holdet er aflyst." and its row says "Aflyst". The reservation is freed, and the member's Notifikationslog gets "Dit hold den … er aflyst. Din booking eller ventelisteplads er fjernet."

**6. As Admin**, log in as `admin@fitlife.example` and open "Konti" (`/admin/konti`). "Giv træner" gives an account the role Træner, from its next log-in.

**The public URL.** https://edb-fitlife.switzerlandnorth.azurecontainer.io is up around the clock: `azure-keepalive.yml` keeps it running and moves it to the next Azure subscription when a credit runs out ([`deploy/azure/README.md`](deploy/azure/README.md)). It runs the last release from `main`, not `develop`, with the same demo accounts and class schedule, and their passwords are the deploy's own, not those in `.env`. The portal pages of steps 3 to 6 are there too. What is compose only is not: the status page with its demo log-in buttons, and "Lokal test: afvis den første betaling".

**7. Logs and tests.**

- Grafana is at http://localhost:8080/grafana/: log in with `GRAFANA_ADMIN_USER` and `GRAFANA_ADMIN_PASSWORD` from `.env`. To see one request's lines from every service, follow its `X-Correlation-ID` as [Logging and monitoring](deploy/compose/README.md#logging-and-monitoring) says.
- Run every Postman collection, which starts and stops its own stack, with `tools/ci/api-tests.sh`. To run the waitlist flow against the stack you already started:

  ```bash
  npx newman@6.2.3 run tests/postman/e2e/waitlist-flow.postman_collection.json -e tests/postman/environments/local.postman_environment.json
  ```

  More in [Running](tests/postman/README.md#running).

Stop the stack with `docker compose down` from `deploy/compose/`, or `docker compose down -v` to delete the data too.

## Workflow in one line

```
issue → failing test → simplest implementation → refactor (if small) → PR into develop → CI → at least one signoff → merge
```

- Branch from `develop`: `git switch -c feature/<issue>-<name> origin/develop --no-track`, e.g. `feature/12-reserve-class-session` (`docs/METHODOLOGY.md` §2.1).
- Open the PR against `develop` with `Closes #<issue>`. Finish through the PR, not `git flow feature finish`.
- Nobody pushes directly to `main` or `develop`.

## Build rules

The build is strict on purpose: warnings are errors, all analyzers are on, and a `.csproj` can't switch the rules off. The rule files in the repo root (`Directory.Build.*`, `Directory.Packages.props`, `.editorconfig`, `.globalconfig`, `SonarLint.xml`, `BannedSymbols.txt`) are code-owned. Background: `docs/TECHNICAL_REFERENCE.md` sections 1–3.

- Build quietly: `dotnet build -v q -clp:NoSummary -tl:off`
- On an analyzer error, run the fixer before you edit by hand: `dotnet format style --diagnostics <ID>` or `dotnet format analyzers --diagnostics <ID>`. The fixes are deterministic and solution-wide.
- Check the formatting (CI runs this in the `format` job): `dotnet format --verify-no-changes --no-restore`
- Add a package: a `PackageVersion` in `Directory.Packages.props`, and a `PackageReference` without `Version` in the `.csproj`
- Check that the rules still work after changing a rule file: `tools/ci/check-build-rules.sh`
- Check that the code style rules still work after changing `.editorconfig` or `.globalconfig`: `tools/ci/check-style-rules.sh`
