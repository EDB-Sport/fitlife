# Instructions for coding agents

This repo is built by a group where everyone uses their own agent setup. The shared rules are in `docs/METHODOLOGY.md`: read it before you start. These are the rules agents most often skip.

## Issues

- **`## Start when`**: an issue that waits on another lists each blocking issue as `#n` in a
  `## Start when` section (`- #262 is merged to develop`), and only when the work uses that
  issue's code, not for an ordering preference. `tools/dev/pr-gates.sh` counts those sections
  transitively and prints, for each open PR, how many open issues it gates, so a reviewer starts
  with the PR that unblocks the most. A `#n` anywhere else in the body is not a dependency.

## Pull requests

Follow `docs/PR_RULES.md`. CI fails a PR whose description doesn't follow the template.

**Writing the PR body:** `tools/dev/pr-body.sh <issue> > body.md` prints the template filled in for that issue; edit it, then `gh pr create --base develop --body-file body.md` (#523).

**Before a review:** run `tools/dev/review-ready.sh <pr>` (5 seconds; on WSL `GH=gh.exe tools/dev/review-ready.sh <pr>`). It checks required checks, conflicts, broken stacks and stale CI (a draft PR can still be reviewed, #470). Not ready means no review.

**Trying a PR by hand:** `tools/dev/preview.sh <pr>` runs the PR's head in its own worktree with the compose stack and prints the URL and the demo log-ins (#521).

**A red CI run:** run `gh run view <run id>` first. Its ANNOTATIONS name each failing check and its first error; the run's summary page in the browser adds a hint. Only then use `gh run view --log-failed`, which can be very long (#132).

**Before every push:** run `tools/dev/check.sh` (restore, build, format, contracts, test, and, when you touched `tools/` or `.github/`, the `*.test.sh` of the scripts you changed, or all of them when a changed file has no test of its own or another script sources it; `--all` runs all of them whatever changed, `--skip <name>` leaves one check out). It prints each step's seconds and the total; the verdict is `all checks green` or one FAIL block per failed check. `--tests-for-changes` runs only the changed test projects and those of the changed `src/` and `libs/` folders: use it in the red/green loop, not for the push. Push once per fix round, not once per fix (#603).

**Waiting for a PR's checks:** `tools/dev/wait-ci.sh <pr>` waits, prints `all checks green` on success, and otherwise prints only the checks that are not green (#377).

## Test and CI logs

- **Local tests:** `dotnet test -c Release -v q -tl:off --logger "console;verbosity=minimal" 2>&1 | grep -E -A15 '^\s*Failed |error [A-Z]+[0-9]+:|^(Passed|Failed)!' | head -120`. It shows the failing tests, compiler errors and each project's summary. No `Passed!` or `Failed!` line means the run did not finish.
- **After a killed or timed-out `dotnet test`:** run `tools/dev/docker-clean.sh` to remove the Testcontainers containers it left behind. Its argument is the minimum age in minutes (default 30), so a running session's containers are kept (#671).
- **CI log:** `gh run view <run id> --log-failed | cut -f3- | sed 's/^[^ ]* //' | grep -E -B3 -A12 '(^FAIL|error|##\[error\])' | head -80`. It shows the failing steps' error lines.

## Code

- **Tests first:** start with a failing test or executable check (`docs/METHODOLOGY.md` section 4).
- **Names come from `GLOSSARY.md`.** In a service, its `CONTEXT.md` "Language in this context" table comes first; open `GLOSSARY.md` only for a term missing there, or when adding one. Never use a name from the glossary's **Avoid** column. A new domain term goes into the glossary in the same PR.
- **Build only what the issue asks for.** Extras go in a new issue (`docs/METHODOLOGY.md` section 5).
- **A UI page or component** fills the PR template's UI block. The shared components in `src/MemberPortal.Web/Components/Shared/` carry most of it, with bUnit tests in `SharedComponentsTests`:
  - every input's label is tied to it (`FormField`)
  - one `h1` per page (`PageHeading`), with no skipped heading level
  - focus is visible on every link, button and input
  - contrast is AA (4.5:1, large text 3:1)
  - no status by colour alone (`Alert` has a word and a role)
- **`docs/legacy/` is history: never follow or cite it.** What is built and why is in `docs/TECHNICAL_REFERENCE.md`.
- **A conflict in `contracts/openapi/` or `contracts/events/` after a rebase:** don't merge the JSON by hand. Take either side, regenerate, stage: `git checkout --ours -- contracts/ && dotnet build -c Release --no-incremental && git add contracts/`. Use the solution build with `--no-incremental`: an incremental build (plain or per-service) skips the OpenAPI generator, so it leaves a stale `openapi` file (events are regenerated either way).
