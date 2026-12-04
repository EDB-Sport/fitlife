# Tests

How tests are organised. The reasons are in `docs/TECHNICAL_REFERENCE.md` section 6 and `docs/METHODOLOGY.md` section 4.

## Layout

| Folder | What goes in it |
|---|---|
| `tests/<Service>.Tests/` | NUnit **unit tests**: one class in isolation, with stubs, fakes or Moq for the boundaries |
| `tests/<Service>.IntegrationTests/` | **Integration tests**: `WebApplicationFactory` (in-process HTTP) and Testcontainers (real MongoDB/RabbitMQ) |
| `tests/FitLife.Flows.IntegrationTests/` | **Flow tests**: two services in one test (one `WebApplicationFactory` each, an `extern alias` per service because every `Program` is global), over one RabbitMQ and MongoDB (#192) |
| `tests/<Name>.Web.Tests/` | bUnit component tests for a Blazor UI (issue #8) |
| `tests/postman/` | Postman collections run by Newman (see `tests/postman/README.md`) |
| `tests/load/` | A k6 **load test** of the reserve call, run by hand in GitHub Actions (see `tests/load/README.md`, #981) |

The project name decides what kind of test project it is. `tests/Directory.Build.props` gives every project whose name ends in `.Tests` or `.IntegrationTests`:
- NUnit, the NUnit adapter and NUnit.Analyzers
- `Microsoft.NET.Test.Sdk`
- **coverlet.collector**, so `dotnet test --collect:"XPlat Code Coverage"` writes a coverage report for every test project
- `using NUnit.Framework;` as a global using

You don't add those packages yourself. Package versions live only in the root `Directory.Packages.props`.

**A unit-test project stays a unit-test project.** The build fails with `FITLIFE002` if a `*.Tests` project references `Microsoft.AspNetCore.Mvc.Testing`, `MongoDB.Driver` or any `Testcontainers` package. Those tests belong in `*.IntegrationTests`.

## Adding a test project

For a service `src/BookingService/`:

```bash
dotnet new nunit -n BookingService.Tests -o tests/BookingService.Tests
```

Then cut the `.csproj` down to this, because the packages come from `tests/Directory.Build.props`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>

  <ItemGroup>
    <ProjectReference Include="../../src/BookingService/BookingService.csproj" />
    <!-- Only what this project needs on top. No Version= (central package management). -->
    <PackageReference Include="Moq" />
  </ItemGroup>
</Project>
```

Delete the template's `UnitTest1.cs`, and add the project to the solution:

```bash
dotnet sln FitLife.slnx add tests/BookingService.Tests/BookingService.Tests.csproj
```

An integration-test project is the same, named `BookingService.IntegrationTests`, with `Microsoft.AspNetCore.Mvc.Testing` and/or `Testcontainers.MongoDb` / `Testcontainers.RabbitMq` instead of Moq.

## Writing tests

- Name tests `Method_Scenario_ExpectedResult`, for example `Reserve_ClassSessionFull_ReturnsConflict`.
- Arrange–Act–Assert, one behaviour per test.
- Use NUnit's constraint assertions: `Assert.That(total, Is.EqualTo(150))`.
- Hand-written stubs and fakes for simple cases; Moq (`Setup`, `Verify`, `Throws`) when you need to check calls or simulate failures. Mock boundaries (repositories, other services' clients, the clock), not domain classes.
- Use `FakeTimeProvider` (`Microsoft.Extensions.TimeProvider.Testing`) instead of `DateTime.Now`.

## Running tests

```bash
dotnet test -c Release --collect:"XPlat Code Coverage"
```

The integration tests need Docker. **On Linux kernels 6.19.0 to 7.0.13** (`docker info --format '{{.KernelVersion}}'`) the pinned MongoDB image doesn't start (MongoDB SERVER-121912): set the environment variable `MONGO_IMAGE`, which every MongoDB fixture reads before its default, to `mongo:8.2` (#646). CI's runners are not affected, and the pinned default stays.

```bash
MONGO_IMAGE=mongo:8.2 dotnet test -c Release
```

Mutation testing with Stryker.NET (config in the root `stryker-config.json`, the build breaks below a 60 % mutation score):

```bash
SINCE=origin/develop tools/ci/mutation.sh
```

This is what the `mutation` CI job runs. It mutates only the C# files changed since `origin/develop`. To mutate everything, run `dotnet tool restore` and then `dotnet stryker`. The HTML report is written to `StrykerOutput/`.

## Browser tests

`tests/MemberPortal.Browser.Tests` (#695, #937, #938) drives the member portal in Chromium with Playwright. A flow that needs state sets it up over HTTP through the gateway (`Support/ApiSeed.cs`): the Træner demo account schedules a class session, a fresh account with a unique e-mail is registered (made a member where the flow needs one), and, where the browser makes no booking, the member's seat is reserved over the API (#964). The flows then drive the portal's pages: `ReserveAndCancelTests` reserves a seat at `/hold` and cancels it at `/mine-hold`; `TraenerCancelsBookedSessionTests` (#964) has the demo Træner cancel that class session at `/personale/hold` and the member see it gone; `WaitlistTests` (#938) has member A join the waitlist of a one-seat class session that member B filled over the API, see the entry under "Venteliste" at `/mine-hold` and leave it; `ScheduleAndCancelTests` (#957) schedules and cancels a class session as the Træner; `NotificationLogTests` (#961) sees a booking's confirmation in the Træner's notification log; `CancelMembershipTests` (#959), `PauseTests` (#958), `AccessTests` (#955), `RoleGateTests` (#956) and `BecomeMemberTests` (#939) cover the membership, log-in, role and sign-up paths. The flows use their own fresh state, so they run again on the same stack. The flows run only with `FITLIFE_BROWSER_TESTS=1`; without it they are skipped (the gate test still runs), so `dotnet test -c Release` and `tools/dev/check.sh` need no browser and no stack.

In CI, `browser-tests.yml` runs them on a pull request only when it has the label `run-browser-tests` (putting the label on starts a run, and each push to the PR starts another), nightly on `develop`, and by hand (Actions, *Run workflow*); never on push (#1209). It is not a required check.

Run them on request with `tools/dev/browser-tests.sh` (`--headed` shows the browser). It checks `http://localhost:8080/health` (or `FITLIFE_BASE_URL`), starts the compose stack when it doesn't answer (creating `deploy/compose/.env` from `.env.example` when it is missing, with `LOGIN_RATE_BURST=40`: the suite logs in more often than `.env.example`'s burst of 10 covers on a fast machine, #964), builds the test project, installs Chromium when the build's revision is missing, and runs the project with `FITLIFE_BROWSER_TESTS=1`. A stack you start yourself keeps your `.env`: set `LOGIN_RATE_BURST=40` there too when the suite is fast enough to reach the gateway's log-in limit. It installs Chromium with `pwsh .../playwright.ps1 install chromium`, the Playwright .NET docs' command (https://playwright.dev/dotnet/docs/browsers), when that `pwsh` runs on the platform of the driver the build copied (a Windows `dotnet.exe` build has the Windows driver); otherwise it installs the `Microsoft.Playwright.CLI` dotnet tool through the same `dotnet` and runs its `playwright install chromium`, which the docs don't describe (they say to install PowerShell) and Microsoft marked deprecated on NuGet. A stack the script starts stays up: stop the default one with `cd deploy/compose && docker compose down -v`.

- **Windows:** run it in Git Bash; the script uses the Windows `dotnet.exe` and Docker Desktop's `docker.exe` on the PATH. Chromium goes to `%USERPROFILE%\AppData\Local\ms-playwright`.
- **WSL:** run it headless. Chromium needs the Linux libraries: `--with-deps` installs them with apt as root (`sudo pwsh .../playwright.ps1 install --with-deps chromium`); `--headed` needs WSLg (Windows 11). With the Windows `dotnet.exe`, the Windows test host doesn't inherit the Linux environment: the script names `FITLIFE_BROWSER_TESTS`, `HEADED`, `FITLIFE_BASE_URL` and `FITLIFE_TRAENER_PASSWORD` in `WSLENV` so the gate, the stack's address and the set-up's password reach it. A Linux `pwsh` can't install the Windows driver's Chromium, so that combination takes the `Microsoft.Playwright.CLI` route through `dotnet.exe` (its `playwright.exe`); a Windows `pwsh` (Git Bash's) takes the `playwright.ps1` route.
- **macOS:** the same command; Chromium goes to `~/Library/Caches/ms-playwright`.

A second stack: `FITLIFE_BASE_URL=http://localhost:8180 tools/dev/browser-tests.sh`; the script starts it with `PORT_OFFSET=100` under the project name `fitlife-browser-tests`, and `docker compose -p fitlife-browser-tests down -v` stops it. `FITLIFE_TRAENER_PASSWORD` is the Træner demo account's password when your `deploy/compose/.env` is not `.env.example`'s.

Debugging, with the Playwright .NET docs' commands:

- `PWDEBUG=1 dotnet test tests/MemberPortal.Browser.Tests -c Release` opens the Playwright Inspector (https://playwright.dev/dotnet/docs/running-tests#debugging-tests).
- `pwsh tests/MemberPortal.Browser.Tests/bin/Release/net10.0/playwright.ps1 show-trace <trace.zip>` opens a trace (https://playwright.dev/dotnet/docs/trace-viewer-intro); the flow doesn't record one by default.
- `pwsh tests/MemberPortal.Browser.Tests/bin/Release/net10.0/playwright.ps1 codegen http://localhost:8080` records locators against the running stack (https://playwright.dev/dotnet/docs/codegen-intro).

The CI workflow is #764.

## tdd-check

Every PR into `develop` or `main` runs `.github/workflows/tdd-check.yml`, which calls `tools/ci/tdd-check.sh`. It fails when:
1. code under `src/` (`.cs` files) changed but no test under `tests/` was added or changed
2. the PR adds a skipped test (`[Ignore]`, `[Explicit]`, `Assert.Ignore`, `Assert.Inconclusive`)
3. the PR removes test cases (the test run lists fewer tests than on the base; a `[TestCase]` → `[TestCaseSource]` cleanup that keeps the same cases passes, #46). The listing runs only when the PR changes a file under `tests/` (#1223).
4. the PR's tests **also pass with `src/` reset to the base branch**, so they don't test the change. A test that doesn't compile against the base counts as failing, which is fine. That they pass with the change is the required `test` job's proof on the same head, so tdd-check doesn't run them there again (#1225).

Run it locally before you open a PR:

```bash
BASE_SHA=$(git merge-base origin/develop HEAD) tools/ci/tdd-check.sh
```
