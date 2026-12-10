# PR rules

Checked by CI (`PR description`, `tools/ci/check-pr-body.sh`):

1. Link the issue: `Closes #<issue number>`, or `Refs #<issue number>` when the PR is only part of the issue. Release and hotfix PRs into `main` have no issue.
2. Fill in **What changed and why**: one or two lines.
3. In **Tests**, tick "No existing test was changed or removed", or say which test changed and why.

The template's **What to verify and how** section is optional, for feature PRs only; CI doesn't require it.

The PR title's prefix sets its category label (`PR labeler`, `.github/workflows/pr-labeler.yml`; the one table, with every prefix and label, is `tools/ci/pr-label.sh`). The prefix is the text before the first `:`, or the whole title when there is none; it is matched case-insensitively, and a table prefix also matches when the title continues after it with a space or `/` (so `Release v0.1.0`, `Hotfix BookingService 0.1.1:`, `Booking API:` and `tools/dev/check.sh:` match). An unknown prefix adds no label and is not an error; a title edit replaces the old category label. The workflow never creates labels: a category whose label does not exist is a proposal to the owner (#652). `tests-modified` and `contract-change` come from the diff (`tools/ci/diff-scan.sh`), never from the title.

Not checked by CI: every domain word in the diff (a type, event, enum, Danish UI text, issue title, or a rule with a number such as days or hours) is a name from `GLOSSARY.md` or gets its row in the same PR, and nothing comes from its Avoid column. A new term goes into `GLOSSARY.md` and the service's `CONTEXT.md`, as the template's tick says (`docs/METHODOLOGY.md` sections 6 and 11).

Not checked by CI: assign yourself to the issue when you start, before you open the PR, so nobody else starts the same work.

A PR that adds or changes an endpoint or a page updates its row in `docs/domain/ACCESS.md`. Checked by CI for the endpoints of BookingService, IdentityService, MembershipService and NotificationService (`AccessTableTests` in each service's integration tests, #489): route, method, roles and AllowAnonymous must match the row, and a row not marked "(planned)" needs an endpoint. Not checked by CI: pages, `/mcp`, and the rows of services without an endpoint yet.

**Lock file diff filtering**: `.gitattributes` marks `**/packages.lock.json` as `linguist-generated`, so GitHub collapses it in the PR diff. Local `git diff` still shows it. `gh pr diff <pr>` ignores `.gitattributes`: add `--exclude '**/packages.lock.json'` to hide lock files. A lock file change can hide a dependency change, so the PR description must name the packages that changed (locked-mode restore in CI, see issue #47).

The rest of the PR rules live in `docs/METHODOLOGY.md`: one issue, one branch, one PR (section 1), branches and merging (section 2.1), review (section 3) and tests first (section 4).

Agents: `gh pr create --fill` and `--body` skip the template. Fill in `.github/pull_request_template.md` in a file and use `gh pr create --base develop --body-file <file>`.

## Review example

A review comment follows the verdict format from `docs/METHODOLOGY.md` section 3:

```
Agent review: approve

- All acceptance criteria are met.
- Tests express the behaviour correctly.
- No scope creep.

Reviewed at `a1b2c3d`
```

For a rejection:

```
Agent review: request changes

- The domain invariant is not protected by the aggregate root.
- Tests do not fail when the rule is removed.
- Cross-context event schema is missing.

Reviewed at `a1b2c3d`
```

The ``Reviewed at `<sha>` `` line records the head sha the reviewer read, as required by `docs/METHODOLOGY.md` section 3.
