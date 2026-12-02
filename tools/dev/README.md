# tools/dev

The helper scripts for a working day on FitLife. Each one is a `*.sh` file in this folder, and each
`*.test.sh` is its own test (no network, exit 0 when it passes). The `ci-scripts` job runs every
`*.test.sh`, and `tools/dev/readme.test.sh` fails when a script here has no line in this README, so a
new script adds its line in the same PR.

Run the commands from anywhere in the repo: they do not depend on the current folder.

## Scripts

| Script | What it does | The command |
|---|---|---|
| `tools/dev/check.sh` | Runs locally what CI's required .NET jobs say: restore, build, format, contracts and test in Release, plus the `*.test.sh` files when the change touches `tools/` or `.github/`. Prints `all checks green` or one FAIL block per failed check. | `tools/dev/check.sh` |
| `tools/dev/check.test.sh` | The tests for `check.sh`, with a stub `dotnet` and fixture files. | `tools/dev/check.test.sh` |
| `tools/dev/pr-body.sh` | Prints a prefilled PR body for an issue, from `.github/pull_request_template.md`, that passes the `pr-description` check. | `tools/dev/pr-body.sh <issue> > body.md` |
| `tools/dev/pr-body.test.sh` | The tests for `pr-body.sh`. | `tools/dev/pr-body.test.sh` |
| `tools/dev/pr-gates.sh` | Prints one line per open PR, `<pr> <N> <closes> <title>`, highest N first: N is how many open issues wait, through their `## Start when` sections, on the issues the PR closes. | `tools/dev/pr-gates.sh` |
| `tools/dev/pr-gates.test.sh` | The tests for `pr-gates.sh`, with fixture JSON through `PR_GATES_ISSUES` and `PR_GATES_PRS`. | `tools/dev/pr-gates.test.sh` |
| `tools/dev/preview.sh` | Runs a PR's head in its own git worktree and compose stack, under its own compose project name, and prints the demo log-ins. | `tools/dev/preview.sh <pr>` |
| `tools/dev/preview.test.sh` | The tests for `preview.sh`, with stub `gh`, `git` and `docker`. | `tools/dev/preview.test.sh` |
| `tools/dev/browser-tests.sh` | Runs the browser tests on request: checks or starts the compose stack, builds `tests/MemberPortal.Browser.Tests`, installs Chromium when it is missing and runs the flow with `FITLIFE_BROWSER_TESTS=1`. `--headed` shows the browser. | `tools/dev/browser-tests.sh [--headed]` |
| `tools/dev/browser-tests.test.sh` | The tests for `browser-tests.sh`, with fake `git`, `curl`, `docker`, `dotnet`, `pwsh` and `playwright`. | `tools/dev/browser-tests.test.sh` |
| `tools/dev/review-ready.sh` | Says whether a PR is ready for review: every required check green, no conflict, no broken stack, no stale CI. Not ready means no review. | `tools/dev/review-ready.sh <pr>` |
| `tools/dev/review-ready.test.sh` | The tests for `review-ready.sh`. | `tools/dev/review-ready.test.sh` |
| `tools/dev/wait-ci.sh` | Waits for a PR's checks and prints `all checks green`, or only the checks that are not green. | `tools/dev/wait-ci.sh <pr>` |
| `tools/dev/wait-ci.test.sh` | The tests for `wait-ci.sh`. | `tools/dev/wait-ci.test.sh` |
| `tools/dev/feature-status.sh` | Writes `status/features.json` for the status page's feature progress section: one entry per milestone with its title, open and closed counts and open issues, from `gh`, and a last entry "Uden milestone" for the open issues without one. The file is generated and never committed (`status/` is in `.gitignore`); the page says "ikke genereret" without it. | `tools/dev/feature-status.sh` |
| `tools/dev/feature-status.test.sh` | The tests for `feature-status.sh`, with a stub `gh`. | `tools/dev/feature-status.test.sh` |
| `tools/dev/board.sh` | Moves an issue's card on the FitLife board (project 7) to `To Do`, `In Progress` or `Review`, adding the issue to the board first if it isn't there. `Done` is left to the board's automation. | `tools/dev/board.sh <issue> "In Progress"` |
| `tools/dev/board.test.sh` | The tests for `board.sh`, with a stub `gh`. | `tools/dev/board.test.sh` |
| `tools/dev/readme.test.sh` | Fails when a `tools/dev/*.sh` has no line in this README. | `tools/dev/readme.test.sh` |
| `tools/dev/docker-clean.sh` | Removes the Testcontainers containers a killed or timed-out `dotnet test` left behind: every container labelled `org.testcontainers.session-id` older than the given minutes, and never a younger one. | `tools/dev/docker-clean.sh [minutes]` |
| `tools/dev/docker-clean.test.sh` | The tests for `docker-clean.sh`, with a fake `DOCKER`. | `tools/dev/docker-clean.test.sh` |

## Prerequisites

- **`gh`**, the GitHub CLI, signed in. On WSL there is no Linux `gh`: set `GH=gh.exe`, e.g.
  `GH=gh.exe tools/dev/review-ready.sh <pr>`.
- **`jq`**, for `pr-gates.sh`, `review-ready.sh`, `wait-ci.sh` and `feature-status.sh`. On macOS: `brew install jq`;
  on Windows: `winget install jqlang.jq`.
- **`python3`** with **PyYAML** (`pip install pyyaml`), for the `scripts` step of `check.sh`: many `tools/ci/*.test.sh`
  run python3, and those that read a workflow need PyYAML. Without them those tests skip on a laptop with one line
  saying why, and fail in CI (#449, #950). On Windows the `python3` on the PATH is often the Microsoft Store alias,
  which exits 49: install Python (python.org, or `winget install Python.Python.3.13`), or turn the alias off
  (Settings > Apps > Advanced app settings > App execution aliases).
- **Docker Desktop**, for `preview.sh` (its compose stack), for `browser-tests.sh` (its compose stack) and
  for `check.sh` (the test step runs the Testcontainers tests). On WSL the Docker CLI must be on the PATH; if it
  isn't, name the Windows CLI:
  `DOCKER="/mnt/c/Program Files/Docker/Docker/resources/bin/docker.exe"`, e.g.
  `GH=gh.exe DOCKER="/mnt/c/Program Files/Docker/Docker/resources/bin/docker.exe" tools/dev/preview.sh <pr>`.
- **The .NET SDK named by `global.json`**, for `check.sh` and `browser-tests.sh` (they find `dotnet` or
  `dotnet.exe` themselves), and **git**, which `check.sh`, `pr-body.sh`, `preview.sh` and `browser-tests.sh` use.
  The pin is exact (`rollForward: disable`, #47): a newer patch of the same SDK doesn't build the repo, because a lock
  file made with one patch fails `--locked-mode` on another (#1018). Don't edit `global.json` to match your SDK;
  install the pinned one side by side, no admin, with the script from https://dot.net/v1/ (`10.0.203` here stands
  for the version in `global.json`):
  - Windows: `dotnet-install.ps1 -Version 10.0.203 -InstallDir $env:LOCALAPPDATA\Microsoft\dotnet`, then put that
    folder first on `PATH` and set `DOTNET_ROOT` to it.
  - Linux, macOS: `dotnet-install.sh --version 10.0.203` (into `~/.dotnet`), then `export DOTNET_ROOT=$HOME/.dotnet`
    and put it first on `PATH`.

  `check.sh` checks for the pinned SDK first and, when it is missing, prints the install command instead of running.
  A PR that moves the pin changes `global.json` and every Dockerfile's `mcr.microsoft.com/dotnet/sdk` tag together;
  `tools/ci/check-sdk-pin.sh` fails when they differ.
- **A GitHub token with the `project` scope**, for `board.sh`: `gh auth refresh -s project`. The FitLife
  board is a GitHub Project.
