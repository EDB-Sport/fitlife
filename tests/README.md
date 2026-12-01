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

`tests/MemberPortal.Browser.Tests` (#695) drives the member portal in Chromium with Playwright: one flow logs in as the Medlem demo account at `/log-ind`, joins membership when the account has none (`/mit-medlemskab`), reserves a seat at `/hold`, sees the reservation at `/mine-bookinger` and cancels it, so it can run twice on one stack. The flows run only with `FITLIFE_BROWSER_TESTS=1`; without it they are skipped (the gate test still runs), so `dotnet test -c Release` and `tools/dev/check.sh` need no browser and no stack. With the compose stack up, set `FITLIFE_BROWSER_TESTS=1`, `FITLIFE_BASE_URL` when the gateway is not `http://localhost:8080`, and `FITLIFE_MEDLEM_PASSWORD` when the stack's demo password is not the default, then run `dotnet test tests/MemberPortal.Browser.Tests -c Release`. Install Chromium once with `pwsh tests/MemberPortal.Browser.Tests/bin/Release/net10.0/playwright.ps1 install chromium`; the local script is #763 and the CI workflow #764.

## tdd-check

Every PR into `develop` or `main` runs `.github/workflows/tdd-check.yml`, which calls `tools/ci/tdd-check.sh`. It fails when:
1. code under `src/` (`.cs` files) changed but no test under `tests/` was added or changed
2. the PR adds a skipped test (`[Ignore]`, `[Explicit]`, `Assert.Ignore`, `Assert.Inconclusive`)
3. the PR removes test cases (the test run lists fewer tests than on the base; a `[TestCase]` → `[TestCaseSource]` cleanup that keeps the same cases passes, #46)
4. the PR's tests don't pass, or they **also pass with `src/` reset to the base branch**, so they don't test the change. A test that doesn't compile against the base counts as failing, which is fine.

Run it locally before you open a PR:

```bash
BASE_SHA=$(git merge-base origin/develop HEAD) tools/ci/tdd-check.sh
```
