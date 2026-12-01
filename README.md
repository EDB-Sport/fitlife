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

**2. The demo accounts.** Identity seeds one account per role: `medlem@fitlife.example` (Medlem), `traener@fitlife.example` (Træner) and `admin@fitlife.example` (Admin). Their passwords are `DEMO_MEDLEM_PASSWORD`, `DEMO_TRAENER_PASSWORD` and `DEMO_ADMIN_PASSWORD` in `deploy/compose/.env`. The demo accounts exist in Identity only and have no membership, and only an active membership may book. So the walk-through signs up new members, and uses the Træner account for the staff step.

**3. The main flow.**

1. Open `/hold` without logging in. You see the class schedule by day, with the free seats of each class session, and "Log ind for at booke".
2. Sign up at `/bliv-medlem` with a name, an e-mail address and a password of at least 8 characters. You are logged in as a member with an active membership and land on the status page.
3. On `/hold`, press "Book" on a class session. You see "Du har en plads på holdet."
4. Open `/mine-bookinger`. The reservation is listed with its class type, centre and start. Press "Afmeld": you see "Din booking er afmeldt." and the list is empty.
5. A waitlist needs a full class session. Log out ("Log ud"), log in at `/log-ind` as `traener@fitlife.example`, and on `/personale/hold` ("Planlæg hold") schedule a class session a few days ahead with 1 seat ("Holdet er planlagt."). Log out, sign up a second member at `/bliv-medlem`, and book that class session on `/hold`. Its row now says "Fuldt hold".
6. Log out, and log in again at `/log-ind` as the first member. On `/hold` the full class session has "Skriv på venteliste". Press it: "Du står på ventelisten som nummer 1."
7. On `/mine-bookinger` the waitlist entry shows its position. Press "Forlad ventelisten": "Du står ikke længere på ventelisten."

**4. Logs and tests.**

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
