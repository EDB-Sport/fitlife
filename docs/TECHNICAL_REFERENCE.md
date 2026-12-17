# Technical reference: what is built, and why

What the FitLife Digital proof of concept has on `develop`, and the reason for each part. It replaces the setup to-do list (in `docs/legacy/`, history only) and keeps its section numbers, so a pointer to "section N" still means the same topic. Where a README or ADR already covers a detail, this file links to it instead of repeating it.

Checked against `develop` on 27 November 2026 (#515). If the repo and this file disagree, the repo wins: fix this file in the same PR.

## 0. Course constraints and principle

- **Every line must be explainable at the oral exam.** The readability limits (sections 3 and 4) serve this.
- **Stack:** .NET 10 and ASP.NET Core Web API, Blazor Web App, NUnit with bUnit, MongoDB behind repositories, RabbitMQ, NLog → Loki → Grafana, Vault, JWT, Nginx, Postman/Newman with Postman Mock Servers, GitHub Actions → Docker Hub → Azure, Docker Compose (local and CI), Bicep and Azure Container Instances (production), Git Flow, Semantic Versioning.
- **Rules live in the compiler and in CI, not in prose.** Agents follow written rules about as often as people do.
- **Humans own the rule files** (`.github/CODEOWNERS`, section 1).
- **CI is the evidence.** "Tests pass" counts only as a green required check.

Two deliberate deviations from the course, each with an ADR: one repo for all services ([ADR 001](adr/001-monorepo.md)), and production on Azure Container Instances instead of on-prem compose ([ADR 002](adr/002-azure-container-instances.md)).

## 1. Repo foundation (one repo for all services)

One repo, so the rule files can't drift between services, there is one CODEOWNERS file and one CI pipeline, and a change across services is one PR. The cost is per-service releases inside one Git Flow (section 9) and a repo-root Docker build context (section 8).

| Path | What it holds |
|---|---|
| `src/<Service>/` | BookingService, IdentityService, MembershipService, NotificationService, McpServer; each with its Dockerfile, and a `CONTEXT.md` for the four bounded contexts |
| `src/MemberPortal.Web/` | The Blazor member portal (section 6a) |
| `libs/` | Shared code-owned libraries: `FitLife.Authentication`, `FitLife.Configuration` (Vault, and the one MongoDB registration from the `MongoDb:*` keys, #1075), `FitLife.Correlation`, `FitLife.Health` (`/health`'s answer, and `PeriodicJob`, the loop of the background jobs with its "MongoDB isn't ready" and "run failed" logs, #1074), `FitLife.Messaging` (RabbitMQ), `FitLife.OpenApi` (the problem details' `code` and its values in each contract: `[ProblemCodes]` on an endpoint, #785), and the shared `nlog.config` |
| `tests/` | Unit, integration and Postman tests: [`tests/README.md`](../tests/README.md), [`tests/postman/README.md`](../tests/postman/README.md) |
| `contracts/` | `openapi/<service>.json` (generated, committed), `events/*.schema.json`, `mcp/tools.json` |
| `deploy/compose/`, `deploy/azure/` | Local and CI stack, and production: [`deploy/compose/README.md`](../deploy/compose/README.md), [`deploy/azure/README.md`](../deploy/azure/README.md) |
| `tools/Analyzers/`, `tools/ci/`, `tools/dev/` | The TEAM analyzers (section 4), the CI scripts and their `*.test.sh`, and developer helpers |

The tdd-check (section 6) tells production code from tests by these paths.

- **One root solution**, `FitLife.slnx`: one `dotnet build` and one `dotnet test` cover everything.
- **`global.json`** pins SDK `10.0.203` with `rollForward: disable`. The Dockerfiles' build stage uses the matching `mcr.microsoft.com/dotnet/sdk:10.0.203-alpine3.23` (#47). A Web SDK project's lock file records an implicit package version that follows the SDK patch, so locked-mode restore needs the same patch everywhere: 10.0.204 fails it with NU1004 (#1018). `tools/ci/check-sdk-pin.sh` fails a PR whose Dockerfile SDK tag differs from `global.json`, and `tools/dev/check.sh` stops first with the install command when the pinned SDK is missing (#1018).
- **`Directory.Build.props`**: `Nullable` and `ImplicitUsings` on, `RestorePackagesWithLockFile`, `NuGetAudit` with `NuGetAuditMode=all`, `ContinuousIntegrationBuild` when `CI=true`. It adds `BannedSymbols.txt`, `SonarLint.xml` and `GLOSSARY.md` as AdditionalFiles and wires in the TEAM analyzers. CI restores with `dotnet restore --locked-mode`.
- **`Directory.Build.targets`** holds the strictness settings (section 2). It is imported after each `.csproj`, so a project can't switch them off.
- **`Directory.Packages.props`**: Central Package Management. A `Version=` on a `PackageReference` is error NU1008, and the analyzers are `GlobalPackageReference`s (section 3).
- **No references between services.** Target `FitLifeCheckNoCrossServiceReferences` fails the build (`FITLIFE001`) when a project under `src/<A>/` references `src/<B>/`. Shared code goes in code-owned `libs/`.
- **One bounded context = one service = one database**, each with its own MongoDB user that reaches only that database ([METHODOLOGY](METHODOLOGY.md) section 11, `deploy/compose/mongodb/init/`). The member portal and McpServer own no database.
- **`.github/CODEOWNERS`** gives `@EDB-Sport/edb-team` the rule files: `.github/`, `global.json`, `Directory.*`, `tests/Directory.Build.*`, `.editorconfig`, `.globalconfig`, `.hadolint.yaml`, `BannedSymbols.txt`, `SonarLint.xml`, `stryker-config.json`, `dotnet-tools.json`, `tools/`, `libs/`, `deploy/azure/`, `docs/adr/`, `docs/METHODOLOGY.md`, `docs/domain/CONTEXT-MAP.md`, `docs/PR_RULES.md`, `AGENTS.md` and `CLAUDE.md`.

## 2. Compiler settings (in `Directory.Build.targets`)

| Setting | Why |
|---|---|
| `TreatWarningsAsErrors=true` | Every rule is an error or off, with nothing in between that agents learn to ignore |
| `WarningLevel=9999` | Every compiler warning wave, also future ones |
| `Features=strict` | A few extra compiler checks |
| `AnalysisLevel=latest-all` | All built-in CA rules; the ones that don't fit are off in `.globalconfig`, each with a reason |
| `EnforceCodeStyleInBuild=true` | Style rules (IDE*) fail the build, not only the editor |
| `GenerateDocumentationFile=true` | Course rule #4, XML comments on public code: CS1591 is an error in `src/`. It also lets IDE0005 fire and puts the comments in the OpenAPI documents |
| `Nullable=enable`, a fixed `NoWarn` | Set again here, so a `.csproj` can't change them |

Test projects get CS1591 and CA1707 off: test names such as `Reserve_ClassSessionFull_ReturnsConflict` need the underscores.

The root `.globalconfig` switches off, each with its reason in the file: CA2007 (`ConfigureAwait`), CA1303 (localization), CA1062 (null checks, covered by nullable), CA1848 (`LoggerMessage` delegates; CA2254 stays on), CA1515 (public types are needed for XML comments and `WebApplicationFactory<Program>`). The Blazor UI's exceptions are in the `[src/*.Web/**.cs]` section of the root `.editorconfig`. Target `FitLifeOnlyRepoGlobalConfig` keeps any other `.globalconfig` out of the build.

## 3. Analyzer packages (`GlobalPackageReference` in `Directory.Packages.props`)

- **SonarAnalyzer.CSharp**, with limits in the root `SonarLint.xml`: cognitive complexity (S3776) 10, nesting (S134) 3, parameters (S107) 5, lines per method (S138) 40, lines per file (S104) 300, operators per expression (S1067) 3. Short, flat methods are what someone can explain line by line.
- **Meziantou.Analyzer**: correctness and async rules with little noise, such as forwarding `CancellationToken`.
- **Microsoft.CodeAnalysis.BannedApiAnalyzers** with the root `BannedSymbols.txt`: `DateTime.Now`/`UtcNow` (inject `TimeProvider`), `Thread.Sleep`, `Task.Result`, `Task.Wait`, `new HttpClient()` (use `IHttpClientFactory`), `Console.WriteLine`, `Environment.GetEnvironmentVariable` (use `IConfiguration`), `Activator.CreateInstance`, `new Random()`. The text after `;` is the compiler message, so the fix comes with the error.
- **Nullable.Extended.Analyzer**: every `!` needs a justifying comment.
- **IDE0079** (unnecessary suppression) is an error, so stale suppressions don't pile up.

## 4. Project-specific Roslyn analyzers (`tools/Analyzers/`)

`Team.Analyzers` (`netstandard2.0`) and its NUnit tests, wired into every project by `Directory.Build.props`. The rules version with the repo, need no package feed, are code-owned, and are built test-first. Each message is an instruction: "Found X. Do Y in Z."

Built: TEAM001 to TEAM013. The rule table, with what each one allows, is in [`tools/Analyzers/README.md`](../tools/Analyzers/README.md). In short: MongoDB only in `*.Repositories` (TEAM001), NLog API only in `Program.cs` (TEAM002), no secrets in log calls (TEAM003), every suppression names an issue (TEAM004), readability limits (TEAM005), every test asserts (TEAM006), no waiting in tests (TEAM007), `*.Models` types are in the glossary (TEAM008), controller actions have a verb and a typed result (TEAM009), no hard-coded URLs in `src/` (TEAM010), no public setters on properties of `*.Domain` types (TEAM011, #582), no conditional expression as a return value (TEAM012, #60), type names follow their kind: `Get<Noun>Query`, an imperative command, a past-tense event (TEAM013, #661).

## 5. Formatting, and tools agents call directly

- **`dotnet format`** (course rule #3), configured by the root `.editorconfig` and `.globalconfig`. CI's `format` job runs `dotnet format --verify-no-changes --no-restore`.
- **Style options in `.globalconfig`**: `var` only when the type is apparent, braces always, block-bodied methods, no conditional expression in place of `if`/`return`, file-scoped namespaces, naming rules.
- **Fixers before hand edits:** `dotnet format style --diagnostics <ID>` and `dotnet format analyzers --diagnostics <ID>`.
- **A quiet build:** `dotnet build -v q -clp:NoSummary -tl:off`. The test and CI log filters are in [`AGENTS.md`](../AGENTS.md).
- Not planned: **SARIF output from the CI build** (`<ErrorLog>`). Warnings are errors, so every finding already fails the `build` job and shows in its log.

## 6. Tests (course rule #1: TDD with NUnit, mocks/stubs)

The test layout, the pyramid, how to run each level and how tdd-check works are in [`tests/README.md`](../tests/README.md); the Postman layout and the mock servers in [`tests/postman/README.md`](../tests/postman/README.md). What is in place:

- **NUnit** with constraint assertions, `Method_Scenario_ExpectedResult` names, Arrange–Act–Assert ([ADR 005](adr/005-nunit.md)). Hand-written fakes for simple cases, **Moq** for interactions and failures.
- **Unit tests stay unit tests:** `tests/Directory.Build.targets` fails the build (`FITLIFE002`) when a `*.Tests` project references Testcontainers, `Microsoft.AspNetCore.Mvc.Testing` or `MongoDB.Driver`.
- **`FakeTimeProvider`** (`Microsoft.Extensions.TimeProvider.Testing`) in place of the banned clock.
- **`WebApplicationFactory`** for in-process API tests. `ApiDocumentationTests` in Booking, Identity, Membership and Notification check that `/scalar/v1` and `/openapi/v1.json` answer 404 in `Production` (course rule #7).
- **Testcontainers** (`Testcontainers.MongoDb`, `Testcontainers.RabbitMq`) for integration tests against the real MongoDB and RabbitMQ. A MongoDB container starts through `ReplaceableMongoDbContainer` (`tests/FitLife.MongoDb.Testing`), which replaces it once when it exits during start (#643, #687).
- **Event schema tests** with JsonSchema.Net against `contracts/events/*.schema.json` (`tests/FitLife.Contracts.Tests`, one `<Event>SchemaTests.cs` per schema, #92, #231 and #863). `EventCoverageTests` there fails an event that has no producer or consumer in `src/`, or no row in [CONTEXT-MAP](domain/CONTEXT-MAP.md) section 5 (#701).
- **Postman collections run by Newman** (`tests/postman/`): `services/` (identity #225, notification #230, mcp-server #630, membership #775, booking #776), `integration/` (booking-membership #228, membership-payment #699), `e2e/` (waitlist-flow #229, log-in-and-roles #857, booking-flow #274), `mocks/` (account registration, payment provider), `smoke/thin-slice` (run by `deploy.yml`), with `local`, `ci` and `azure` environments. `tools/ci/api-tests.sh` runs the `services/`, `integration/`, `e2e/` and mock-test collections against the compose stack (section 10).
- **NLog config tests** (`LoggingConfigurationTests`) load `libs/nlog.config` with `throwConfigExceptions` and check the Loki target and its labels.
- **tdd-check** (`.github/workflows/tdd-check.yml`, `tools/ci/tdd-check.sh`): production changes in `src/` and `libs/` (and, in a second step, `tools/Analyzers/Team.Analyzers/`) come with tests that fail on the base (that they pass on the head is the required `test` job's proof, #1225); no test is deleted or skipped; a PR labelled `refactor` changes no test. A compile error on the base counts as red. It proves that the tests depend on the change, not that they came first: the `red:`/`green:` commits show the order. Details and limits: [`tests/README.md`](../tests/README.md#tdd-check).
- **Stryker.NET** (`tools/ci/mutation.sh`, `stryker-config.json` with `break: 60`) is wired up, but the `mutation` job is disabled: its condition is `github.event_name == 'workflow_dispatch'`, which nothing triggers (owner's call, 25 November 2026). #385 lists what re-enabling it needs.

## 6a. Blazor user interfaces (lightweight)

- **One Blazor Web App, `src/MemberPortal.Web/`**, with Danish routes (for example `/log-ind`, `/bliv-medlem`). Static server-side rendering by default ([ADR 003](adr/003-blazor-render-mode.md)): the JWT never reaches browser script, it travels inside the encrypted, HttpOnly authentication cookie.
- **Typed clients through the Nginx gateway** (`src/MemberPortal.Web/Clients/`), with the portal's own records matching the committed OpenAPI contracts, and no `ProjectReference` to a service. A `BearerTokenHandler` adds the cookie's token.
- **Folders:** a feature's pages in `Components/Pages/<Feature>/` (`Account`, `Booking`, `Membership` and `Staff`; `Home` and `Error` at the root), a service's client with its records and exception in `Clients/<Service>/` (`Booking`, `Identity` and `Membership`; shared `ClientRegistration` and `BearerTokenHandler` at the root), and a component more than one feature uses in `Components/Shared/`.
- **Staff pages** (`Components/Pages/Staff/`, routes under `/personale/`) have `[Authorize(Policy = FitLifePolicies.TraenerOrAdmin)]`, and their nav link sits in an `<AuthorizeView Policy=...>` with the same policy. The log-in cookie carries the token's roles for that (#774); a logged-in person without the role is sent to `/ingen-adgang` (`AccessDeniedPath`, #896), a page with the layout and one sentence. Each service still checks the token's role (ADR 009).
- **Security headers on every answer** (#1036): `Content-Security-Policy: frame-ancestors 'none'` and `X-Frame-Options: DENY` against clickjacking, `X-Content-Type-Options: nosniff`, and `Referrer-Policy: strict-origin-when-cross-origin`. One middleware at the top of `Program.cs` sets them in `OnStarting`, so the 404s and the error page carry them too, and compose and Azure get the same headers (nginx sets none). Blazor's own `frame-ancestors 'self'` is turned off. No `script-src` or `style-src` policy yet.
- **Namespaces follow the folders.** A move changes no route, markup or behaviour (METHODOLOGY section 8).
- **Danish sentences, never a service's own text:** `ErrorSentences.cs` maps each rejection to a sentence.
- **bUnit tests** in `tests/MemberPortal.Web.Tests` with the clients faked; the cookie and the form posts in `tests/MemberPortal.Web.IntegrationTests`.
- **Logic in `.razor.cs` code-behind**, not in `@code` blocks, so the analyzers read it and tdd-check sees it.
- **Browser tests** in `tests/MemberPortal.Browser.Tests` (Playwright, #695): flows in Chromium against the compose stack, one per portal path: members reserve and cancel seats, a Træner schedules and cancels class sessions and reads a booking's confirmation in the notification log, members pause and cancel their membership, members join a full class session's waitlist and leave it (#938), and the log-in, role-gate and Bliv medlem paths (the list is in [`tests/README.md`](../tests/README.md#browser-tests)). A flow that needs state sets it up over the API (`Support/ApiSeed.cs`): it schedules a class session, registers a new member and, where the browser makes no booking, reserves the member's seat (#964). The flows run only with `FITLIFE_BROWSER_TESTS=1`: locally through `tools/dev/browser-tests.sh` (#763), in CI through `browser-tests.yml` and `tools/ci/browser-tests.sh` (#764), which is not a required check, so a browser flake blocks no merge.
- A browser test framework was first left out on purpose (YAGNI). #695 added one, because Newman reaches the API but nothing drove the portal's pages in a browser.

## 7. Logging and monitoring (course rule #8: NLog → Loki → Grafana)

- **NLog in `Program.cs`** with `UseNLog()`, inside try/catch/finally with `LogManager.Shutdown()`. Classes log through `ILogger<T>` with message templates (TEAM002, CA2254). Each service logs `Starting {Service} {Version}` at startup.
- **One shared [`libs/nlog.config`](../libs/nlog.config):** a Loki target with a `JsonLayout` (`includeEventProperties="true"`), `throwConfigExceptions="true"`, and the labels `app`, `server` and `version` only. Everything else, ids included, goes in the JSON body.
- **Correlation ID:** Nginx sets `X-Correlation-ID` when the request has none; `libs/FitLife.Correlation` has the middleware (into the logging scope), the `DelegatingHandler` for outgoing calls, and the RabbitMQ publisher and consumer carry it in the message header.
- **Request log:** one middleware in the same lib, registered in the four services, writes one line per finished request with method, route template, status code and elapsed milliseconds; `/health` and `/health/live` are left out (#976). Grafana computes request rate, 5xx share and p95 latency from those lines, and alerts when Booking's p95 is over 2 seconds for 5 minutes. Not built: Prometheus, OpenTelemetry or tracing.
- **Grafana as code** in `deploy/compose/grafana/provisioning/`: the Loki datasource, the dashboards, the alert rules (error rate, and Booking's latency), and the group's e-mail contact point and notification policy (one message per alert group per 4 hours, #1151), reached at `/grafana/` through Nginx ([`deploy/compose/README.md`](../deploy/compose/README.md)). Azure runs Loki and Grafana in the container group with the same files, Grafana at `/grafana/` on the public URL (#277, [`deploy/azure/README.md`](../deploy/azure/README.md)).
- **Health endpoints:** every service and the portal map `/health`; compose uses them as health checks and Azure as probes, except that a service that reads from RabbitMQ, and Membership for its pending events (#1032), also maps `/health/live`, with no dependency checks, for Azure's liveness probe (`deploy/azure/README.md`). The answer is JSON with the overall `status` and the service's `AssemblyInformationalVersion` as `version`, which the status page shows (`libs/FitLife.Health`, #716); the status code is the health checks' own. A RabbitMQ consumer has its own health check (`libs/FitLife.Messaging/RabbitMqConsumerHealthCheck.cs`).
- **Pinned image versions** in compose and Bicep (`grafana/loki:3.6.22`, `grafana/grafana:13.3.1`, `mongo:8.0.38`, `rabbitmq:4.4.1-management`, `nginx:1.30.7-alpine`, `hashicorp/vault:2.2.2`). `deploy-check` fails on `:latest` or a missing tag, and `tools/ci/image-versions.sh` on two versions of one image ([ADR 004](adr/004-pinned-image-versions.md)).
- Not built: **semantic monitoring**, a nightly booking flow against Azure in `monitor.yml` (#24).

## 8. Contracts and Docker

- **OpenAPI generated at build time and committed** to `contracts/openapi/<service>.json` (`Microsoft.Extensions.ApiDescription.Server`). CI's `contract` job regenerates them and fails on a difference (`tools/ci/check-contracts.sh`); `MapOpenApi()` stays development-only.
- **Breaking-change check:** `tools/ci/oasdiff-breaking.sh` compares each contract with the one at the service's last `<service>/vX.Y.Z` tag.
- **Event breaking-change check:** `tools/ci/events-breaking.sh` compares each `contracts/events/*.schema.json` with the one at the newest `vX.Y.Z` release tag (the release as a whole, not a service's tag). A required property that is gone or newly required, or a property that no longer has a type or format it had, is breaking; a new schema file or an optional property is not. It needs no image, only git and the shell's own awk and sort, and the release gate (`tools/ci/release-gate.sh`) runs it.
- **Event schemas** in `contracts/events/` ([README](../contracts/events/README.md), #92, #231 and #863), generated from the integration event records in `libs/FitLife.Messaging/Events/` and committed; CI's `contract` job fails on a difference (#491). A PR that changes `contracts/` gets the `contract-change` label (diff-scan, section 10).
- **Transactional outbox in Booking** (#980): a command saves its integration events in the class session's own MongoDB document (`PendingEvents`), in the same write as the change, so both are stored or neither. `Jobs/PendingEventsJob` publishes them in order every `PendingEvents:Interval` and removes each one once RabbitMQ has confirmed it; while RabbitMQ is down they wait. Delivery is at least once: each pending event keeps its id as the message's `MessageId`, and Notification stores a notification once (its id comes from the event), so a second delivery sends nothing. Membership does the same with its four events in the membership's document (#1032), and its `/health/live` keeps the container running through a RabbitMQ outage.
- **Booking gives up on Membership in under 2 s** (#991): its Membership client reads `Membership:Resilience` from `appsettings.json` (attempt time-out 0.6 s, one retry after 0.1 s, 1.5 s in all, circuit breaker at 50 % of 10 calls) instead of the standard handler's defaults (up to 3 retries with growing pauses, up to 30 s in all). api-tests run 46695037120 measured 28 s for the 503 `MembershipUnavailable`; its log shows no split between attempts and pauses. Without the section the service fails on the first call. The values and the reasoning are in `src/BookingService/CONTEXT.md`; `api-tests.sh` fails at over 5 s.
- **A failed event is tried again after a growing wait** (#1204): `RabbitMqEventConsumer` rejects a message whose subscriber threw only after 1, 2, 4, 8 and then 16 s (`QueueTopology.RedeliveryWait`, by RabbitMQ's `x-delivery-count`), about half a minute over the 5 redeliveries, so MongoDB restarting or a lost connection doesn't dead-letter it. The wait isn't awaited inside the delivery: the message stays unacknowledged and the consumer goes on with the next one. A stop or a closed channel during the wait gives the message back to the queue. The last failed delivery, and a body that isn't the event, are rejected without requeue at once and logged at Error as `... message <MessageId> is dead-lettered` with the queue ([contracts/events/README.md](../contracts/events/README.md#on-the-wire-libsfitlifemessaging)). Tests use a fake clock or `FastTimeProvider` (timers 100 times as fast) so the waits don't slow `test` down.
- **Multi-stage Dockerfiles**, one per service and for the portal, built with the repo root as context (`docker build -f src/<Service>/Dockerfile .`), so restore sees the central package versions and the rule files. Build stage `sdk:10.0.203-alpine3.23`; runtime `aspnet:10.0.15-alpine3.24`, the same tag in all six. Each runtime stage runs `apk upgrade --no-cache busybox libcrypto3 libssl3` before `USER $APP_UID`, because the tag still ships openssl 3.5.9-r0 and busybox 1.37.0-r31 and Trivy fails the image on CVE-2026-124709 (fixed in 3.5.9-r2, #1013) and CVE-2026-140044 (fixed in 1.37.0-r32, #1242); the line goes when the image-scan is green without it. `check-dockerfile-busybox-upgrade.sh` fails a runtime stage whose `apk upgrade` line doesn't name busybox. Every image runs as a non-root user (`USER $APP_UID`), and `tools/ci/check-service-image.sh` fails an image that runs as root, also under `--build-only` (#666). `check-dockerfile-restore-order.sh` and `check-service-image.sh` check the layout; the root `.dockerignore` keeps `bin/`, `obj/` and tests out.
- **hadolint** on every Dockerfile and **gitleaks** on every push and PR (`security.yml`). **Trivy** on the images a PR changes (`image-scan.yml`, `tools/ci/image-scan-plan.sh`) and on every release image (`release.yml`).

- **MongoDB backup and restore** (#1150): `tools/ops/mongodb-backup.sh` writes one gzip archive of every database with `mongodump` in the compose stack's `mongodb` container (default `backups/`, which git ignores), and `tools/ops/mongodb-restore.sh --yes <archive>` puts it back with `mongorestore --drop`, leaving out `admin` and `config` (the service users come from `deploy/compose/mongodb/init`). The root password is read inside the container and handed to `mongodump` and `mongorestore` in a temporary config file (`tools/ops/mongodb-as-root.sh`), never passed as an argument. Git ignores `*.archive.gz` anywhere in the repo. A backup is taken by hand, so the data at risk (RPO) is everything since the last one. The `api-tests` CI step backs up, drops the booking database, restores, finds the demo Medlem's reservation again and prints the restore's milliseconds (the RTO of one lost database). Azure has no backup on purpose: its MongoDB is on an emptyDir and seeded with demo data on start (#650).

## 9. Git Flow and Semantic Versioning per service (course rules #2, #10 and #11)

The branching rules, merging with merge commits and the release steps are in [METHODOLOGY](METHODOLOGY.md) section 2.1. What the tools add:

- **Each service's `<Version>` lives in its `.csproj`** and is raised on the release branch. The .NET SDK derives `AssemblyVersion` and `FileVersion` from it.
- **Prepare release** (`prepare-release.yml`, `tools/ci/prepare-release.sh`, #342): a person starts it with the release number `x.y.z`, a default bump (`patch`, `minor` or `major`) and optional bumps per service (`bookingservice=major`). It cuts `release/x.y.z` from `develop`, raises `<Version>` in the `.csproj` of every service that changed since its last tag (by the gate's change rules; a breaking API change always raises MAJOR, an unchanged service keeps its version), pushes a commit that changes only `.csproj` files and opens the release PR into `main`, whose body lists service → old → new version and the oasdiff result. So its versions pass the release gate by construction. It uses the `fitlife-release-bot` App token (#347) with contents and pull-requests write, so the required checks run on that PR, and the commit's author is the App's bot user (`<app-slug>[bot]`, its user id from `gh api users/<app-slug>[bot]`, #1017). `release.yml` tags with `GITHUB_TOKEN`, so its tags stay `github-actions[bot]`'s. A person checks the versions and approves the PR. Locally: `tools/ci/prepare-release.sh 1.2.0 minor bookingservice=major > body.md` on the release branch.
- **The release gate** (`release.yml`, `tools/ci/release-gate.sh`) on PRs into `main`: every service changed since its last tag (in `src/<Service>/`, a `libs/` project it uses, or a root build file, #112) has a higher version; a hotfix raises one service's PATCH; a breaking OpenAPI change raises MAJOR.
- **On merge to `main`** (`release.yml`, `tools/ci/release-plan.sh`): for each service with an untagged version, the image is built, scanned by Trivy, pushed to Docker Hub as `X.Y.Z`, `X.Y`, `X` and `latest` (`docker/metadata-action`), and the commit is tagged `<service>/vX.Y.Z` plus `vx.y.z`. No deploy follows: a deploy is started by hand (section 9a, #653).
- **The back-merge PR** (`release.yml`, `tools/ci/back-merge-pr.sh`, #341): after the tags, the release workflow opens a PR `main → develop` titled "Back-merge <release ref> into develop", with the release tags, or updates the one already open. Its head is `main` itself, so nothing is pushed; a merge conflict is resolved by a person on a branch. It uses a token of the GitHub App `fitlife-release-bot` (#347), so the required checks run on it. A person reviews and merges it.
- **Continuous Delivery into Azure:** a human decides by merging the release PR and approving the deploy; the pipeline does the rest.
- Not planned: **CI setting `AssemblyVersion`/`FileVersion`, and `kzrnm/get-net-sdk-project-versions-action`**. The SDK derives both from `<Version>`, and `release.yml` reads the version with `tools/ci/release-plan.sh`.
- **On push to `develop`** (`develop-images.yml`, `tools/ci/develop-plan.sh`): each service whose `:develop` image is missing or older than its source is built, scanned by Trivy and pushed to Docker Hub as `:develop` and `:sha-<short>`. `deploy/compose/compose.develop.yml` runs those images instead of building them (#340).

## 9a. Production on Azure: Bicep + Azure Container Instances

One container group on ACI in `switzerlandnorth`, described in Bicep (`deploy/azure/main.bicep`, `modules/storage.bicep`, `modules/containers.bicep`, `main.bicepparam`, `budget.bicep`), with the same Nginx template as compose in front, which also terminates HTTPS on 443 with a Let's Encrypt certificate from its own ACME module ([ADR 013](adr/013-tls-in-nginx-with-its-acme-module.md)), then the released services, the portal, MongoDB, RabbitMQ and Vault, and Loki and Grafana (#277). Why ACI and one group: [ADR 002](adr/002-azure-container-instances.md). The containers, ports, probes, secrets, CPU and memory, and how to deploy: [`deploy/azure/README.md`](../deploy/azure/README.md). The payment provider is outside the group: Membership charges through a Postman Mock Server, whose address is the repository variable `PAYMENT_PROVIDER_MOCK_URL`, never a file; without it the monthly charge stays off (#762). Identity mails a Nulstillingslink over SMTP (#1097): in compose to Mailpit, a local mail catcher, and in production through Gmail SMTP with a group account's app password (#1285: an ACS SMTP log-in needs an app registration, which the tenant blocks). The app password is the secret `SMTP_PASSWORD` of the GitHub environment `production`, which `deploy.yml` is to pass into Vault's `secret/identity-svc` like the other secrets; that wiring is #1285 ([ADR 012](adr/012-mail-provider.md)).

`deploy.yml` runs only when someone starts it (#651; a release no longer starts it, #653): it waits for one approval on the `production` environment, logs in with OpenID Connect, prints `az deployment group what-if`, deploys, waits for HTTPS, runs the Newman smoke test (`tests/postman/smoke/`) and stops the container group 30 minutes after it started. `azure-sweep.yml` stops anything left running every 12 hours (`tools/ci/azure-stop-plan.sh`). A milestone is checked on the public URL with `milestone-acceptance.yml`, also only on request (#694): it calls `deploy.yml` with a commit from `develop` or `main`, which runs the collections in `tests/postman/e2e/` after the smoke test and stops the group in the same way. `deploy/azure/topology.test.sh` and `deploy-versions.test.sh` check the Bicep in CI.

## 10. CI pipeline

Workflows in `.github/workflows/`. The `ci.yml` jobs print their first error as an annotation through `tools/ci/summarize.sh` (#133).

| Workflow | Jobs | What runs |
|---|---|---|
| `ci.yml` | `plan`, `restore`, `build`, `format`, `test`, `contract`, `ci-scripts`, `build-rules`, `stack-check`, `mutation`, `diff-scan`, `pr-gate`, `format-contract`, `scripts-and-rules` | `plan` (PRs only, not a required check: `tools/ci/dotnet-plan.sh`) skips the .NET jobs `restore`, `build`, `format`, `test`, `contract` and `build-rules` when a PR changes only Markdown the build doesn't read, and fails open (#568); locked restore; the build with every analyzer and build rule; `dotnet format`; `dotnet test` with coverage (ReportGenerator, uploaded as an artifact) and a trx and an html file per test project (artifact `test-results`, also from a red run, #1376); the contracts and oasdiff; static checks (actionlint, shellcheck) and every `tools/ci/*.test.sh` and `tools/dev/*.test.sh`; `check-build-rules.sh` (each build rule still fails a build); `check-style-rules.sh` (each code style rule still fails a build), in `scripts-and-rules` only, when `.editorconfig`, `.globalconfig`, `Directory.Build.props`, `Directory.Build.targets`, `BannedSymbols.txt` or the script changes (`style_plan` in `tools/ci/changes.sh`, run by `plan`; it fails open, so push runs run it too, #1034); `stack-check.sh` (no commits of another open PR); mutation (disabled, section 6); diff-scan. `pr-gate` (stack-check and diff-scan), `format-contract` (format and contract) and `scripts-and-rules` (ci-scripts, build-rules and the style rules, with only the build-rules and style rules steps skipped by `plan`) run the same checks in fewer jobs, next to the old ones until the owner swaps the required checks; a later PR removes the old jobs and `restore` (#606) |
| `tdd-check.yml` | `tdd-check` | Section 6 |
| `pr-description.yml` | `pr-description` | `tools/ci/check-pr-body.sh`: the issue link, "What changed and why", the answer about existing tests ([`docs/PR_RULES.md`](PR_RULES.md)) |
| `security.yml` | `security` | gitleaks, hadolint |
| `dependency-review.yml` | `dependency-review` | GitHub's Dependency Review on every PR: a new dependency with a known vulnerability fails it, NuGet included, which Dependabot doesn't watch. Not a required check (#769) |
| `deploy-check.yml` | `deploy-check` | `tools/ci/deploy-check.sh`: `docker compose config`, no `:latest`, `nginx -t` on the rendered template, `gcx` lint of the Grafana files, `az bicep build` and `lint`, every `deploy/**/*.test.sh`, `image-versions.sh` |
| `api-tests.yml` | `api-tests` | `tools/ci/api-tests.sh`: Newman against the compose stack, HTML reports as artifacts; then NotificationService's health with RabbitMQ stopped (`/health` 503, `/health/live` 200) and started again (#698), a seat reserved while RabbitMQ is stopped whose `ReservationMade` is in the member's notification log once it is started (#980), a pause made while RabbitMQ is stopped (200) that frees that seat once it is started (#1032), and booking with Membership stopped and started again (#979), the 503 within 5 s (#991) |
| `image-scan.yml` | `image-scan-plan`, `image-scan` | Trivy on the images the PR changes |
| `browser-tests.yml` | `browser-tests` | `tools/ci/browser-tests.sh`: the browser tests (section 6a) against the compose stack, on a PR only when it has the label `run-browser-tests` (putting it on starts a run, each push to the PR another), nightly on `develop` and by hand, never on push (#1209); a failed flow's trace and screenshot as artifacts. Not a required check (#764) |
| `release.yml`, `deploy.yml`, `prepare-release.yml`, `develop-images.yml` | | Sections 9 and 9a |
| `milestone-acceptance.yml` | `commit`, `deploy` | By hand: a milestone acceptance run on Azure (section 9a, #694) |
| `pr-labeler.yml` | `label` | Sets a PR's category label from its title prefix, with the table in `tools/ci/pr-label.sh` (#652). It runs on `pull_request_target` and never checks out or runs the PR's code |
| `develop-red.yml` | `develop-red` | After a push workflow on `develop`: opens the issue "develop is red" on a failed required check, closes it on the next green push (`tools/ci/develop-red.sh`, #787) |
| `reports-pages.yml` | `pages-build`, `pages-deploy` | After a push run of CI or api-tests on `develop`, and nightly: publishes the newest coverage report, one results table on the index with the newest result of every .NET test project and every Newman collection (passed, failed, skipped, each suite's report linked, #1377) on GitHub Pages, https://edb-sport.github.io/fitlife/ (`tools/ci/reports-pages.sh`, #771), with the team stats page https://edb-sport.github.io/fitlife/stats/ (pull requests merged per week, commits per day, CI on `develop`, the DORA and flow tables, mutation score), recomputed from the GitHub API on each run (`tools/ci/stats-pages.sh`, #1185), and the TDD page https://edb-sport.github.io/fitlife/tdd/ (each issue's first `red:` and `green:` commit, whether the `red:` came first, a count per service), read from the full git history of `develop` (`tools/ci/tdd-pages.sh`, #1378). Not a required check |
| `azure-keepalive.yml` | `check`, `deploy` | Every 30 minutes, or by hand: keeps the production container group up in the first Enabled subscription, deploys it there when it is missing |
| `azure-power.yml` | `power` | Starts or stops the production container group by hand, after one approval on `production` (#278) |
| `delivery-metrics.yml` | `delivery-metrics` | Weekly metrics in the job summary: delivery (DORA, `tools/ci/delivery-metrics.sh`), then Kanban flow per milestone, which is throughput, cycle time, lead time and work in progress (`tools/ci/flow-metrics.sh`, #983) |
| `load-test.yml` | `load-test` | By hand: k6 against the compose stack, 100 members reserve one class session with 20 seats at once; fails on overbooking, a 5xx or p95 over 2 s ([`tests/load/README.md`](../tests/load/README.md), #981) |

**`tools/ci/diff-scan.sh`** looks only at lines the PR adds and fails on `ExcludeFromCodeCoverage`, a `.editorconfig` or `.globalconfig` outside the repo root, and `continue-on-error: true` or `if: false` in a workflow. It labels the PR `tests-modified` when existing lines under `tests/` change, and `contract-change` when `contracts/` changes.

Which checks are required is set in the repository's rulesets, not in a file; `gh pr checks <n> --required` lists them, and `tools/dev/review-ready.sh` reads them ([`AGENTS.md`](../AGENTS.md)).

## 11. Agent threats and countermeasures

| Threat | How it shows up | Countermeasure |
|---|---|---|
| Silencing the compiler | `#pragma warning disable`, `[SuppressMessage]`, `#nullable disable` | TEAM004 (issue reference required), IDE0079 |
| Switching rules off in a project | `<NoWarn>`, `<TreatWarningsAsErrors>false`, `<Nullable>disable` in a `.csproj` | Strictness sits in `Directory.Build.targets`, which is imported after the `.csproj` and overwrites it |
| Loosening a rule | Editing the root `.editorconfig` or `.globalconfig`, or adding a nested one in a subfolder | CODEOWNERS on the root files; diff-scan rejects nested ones |
| Hiding nulls | `!`, `null!`, `default!` | Nullable.Extended.Analyzer |
| Deleting or skipping tests | Removed or commented-out tests, `[Ignore]`, `[Explicit]`, `IgnoreReason`, `Assert.Ignore`, `Assume.That` | tdd-check steps 1–3 |
| Tests that check nothing | No assertion in a `[Test]` | TEAM006 |
| Integration tests disguised as unit tests | A `*.Tests` project starting a real database | Unit-test isolation check in `tests/Directory.Build.targets` |
| Tests written after the code | Tests that pass even without the change | tdd-check step 4 catches tests that don't depend on the change; only `red:`/`green:` commits show the order |
| Weak tests | Assertions that pass whatever the code does | Stryker threshold in a code-owned config (the job is disabled today, section 6) |
| Changing the expected value to match buggy output | An edited `Is.EqualTo(...)` in an existing test | `tests-modified` label + review rule in METHODOLOGY §3 |
| Hiding code from measurement | `[ExcludeFromCodeCoverage]`, editing Stryker's `mutate` or thresholds | diff-scan, CODEOWNERS on `stryker-config.json` |
| Swallowing exceptions to make tests pass | `catch (Exception) { }` | CA1031, Sonar S2486 and S108 |
| Over-building and complexity | Long methods, deep nesting, needless abstractions | Sonar limits + YAGNI in review (METHODOLOGY §5) |
| Shortcuts between services | A `ProjectReference` from one service to another | Build-time check in `Directory.Build.targets`; shared code only in code-owned `libs/` |
| Ad-hoc dependencies | New packages, `Version=` in a `.csproj` | Central Package Management (NU1008), lock files, CODEOWNERS on `Directory.Packages.props`, NuGet audit |
| Silent breaking API or event changes | Renamed fields, removed endpoints | Committed OpenAPI + oasdiff + release gate; event JSON Schemas + tests; `contract-change` label |
| Version numbers that lie | A changed service with no new version, MINOR after a breaking change | Release gate (section 9) |
| Type-system tricks | `dynamic`, reflection | TEAM005, BannedSymbols |
| Hard-coded URLs or connection strings | `"http://booking-svc:8080"`, `"mongodb://..."` in code | TEAM010, gitleaks |
| Weakening CI itself | Deleting a job, `continue-on-error`, `if: false` | Required checks by name, CODEOWNERS on `.github/`, diff-scan |
| Logging secrets or personal data | `LogInformation("... {Password}", ...)` | TEAM003 |
| Flaky tests from time or randomness | `DateTime.Now`, `new Random()`, `Thread.Sleep` | BannedSymbols, TEAM007, `FakeTimeProvider` |
| Merge churn from parallel agents | Formatting diffs, conflicting lock files | `dotnet format` in CI, lock files, one open PR per area (METHODOLOGY §10) |
| Hand-made changes in Azure | Settings changed in the portal, or a manual deploy of an unreleased image | Bicep is the only way in: CODEOWNERS on `/deploy/azure/`, the approved `deploy.yml`, `what-if` in the log |
| Secrets in infrastructure files | A password in `main.bicepparam` or a workflow file | `@secure()` parameters fed from GitHub secrets, gitleaks |

**What no tool can verify,** which review still owns:
- That a failing test fails for the right reason. tdd-check proves the test depends on the change, not that it tests the right thing.
- That names and structure make sense. TEAM008 and the Sonar limits keep code small and consistent, not clear.
- That every group member can explain the code at the exam.

The course mapping (section 12 of the old list) is not carried over: it stays in the old list in `docs/legacy/`, and course material is added by hand when needed.

## 11a. Personal data (GDPR): a known gap

Decided on 2026-12-04 ([#1193](https://github.com/EDB-Sport/fitlife/issues/1193)): the PoC documents this and builds nothing for it. **It deletes nothing of a person's data and keeps it for ever** (the exceptions are in the table); no endpoint deletes an account, a member or their data.

| Service | Personal data it holds | Kept |
|---|---|---|
| Identity, `accounts` | E-mail address, password hash, roles | For ever |
| Membership, `members` and `memberships` | Account id, name, whether other members see the first name; membership, pause period, payments owed | For ever, also once Afsluttet |
| Booking, `classSessions` | Member ids on reservations and waitlist entries; the instructor's name and account id | For ever, also on past class sessions |
| Booking, `cancelledMemberships` | Member id and last training day | Until the seats after the last training day are freed (#913) |
| Notification, `notifications` | Member id and the text of every notification | For ever |
| Training | Nothing yet: the service has `/health` only. Its feature issues add helbredsdata, a special category (art. 9; #1112, #1113, #1114) | – |
| Loki | Log lines with account and member ids (e.g. the MCP `ToolCallLog`) | 7 days (`deploy/compose/loki/loki.yml`) |

A real FitLife would need at least:

- **Deletion across the services** (art. 17): a person's account deleted in Identity, and every other service deleting or anonymising what it holds about them, backups (section 8) included.
- **Retention periods** (art. 5(1)(e)): how long each kind of data is needed, and a job that removes it after that.
- **Access to one's own data** (art. 15): one place where a person gets what every service holds about them.
- **A record of processing activities** (art. 30).
