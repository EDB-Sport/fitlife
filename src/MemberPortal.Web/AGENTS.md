# MemberPortal.Web: notes for agents

Repo-wide rules: root `AGENTS.md`, `docs/METHODOLOGY.md` and `docs/PR_RULES.md`. This file says where the member portal's facts live.

## What it owns

Nothing: it is a channel, not a bounded context, and it holds no business rule ([`CONTEXT-MAP`](../../docs/domain/CONTEXT-MAP.md) section 3). It is a Blazor UI that calls the services through the gateway, and the services own the data and rules behind each page. The one exception is the local status page (`DevTools:Enabled`), which reads each `/health` in `DevTools:HealthUrls` and RabbitMQ's `/api/queues` directly over the compose network, the feature status file at `DevTools:FeatureStatusPath`, and the smoke collection's report at `DevTools:NewmanReportPath`, served at `/status/newman-rapport` (`DevTools/`). Its buttons log in as the demo accounts through Identity, with the passwords in `DevTools:Demo*Password` (compose only); "Opdater" reads Notification's delivery log for the logged-in demo Medlem with a demo Træner token (#722).

## Commands

- Unit tests: `dotnet test tests/MemberPortal.Web.Tests -c Release`.
- Integration tests: `dotnet test tests/MemberPortal.Web.IntegrationTests -c Release` (needs Docker).
- Run in the stack, from `deploy/compose/`: `docker compose up -d --wait member-portal`; the gateway sends it every path that isn't `/api/`, `/health` or `/grafana/`, so it is http://localhost:8080/.
- Compose name: `member-portal` (also Loki's `app` label). With `dotnet run` it reaches the stack's APIs through `Gateway:BaseUrl` in `appsettings.Development.json`.

## Pages: the error and loading pattern (#773)

Every page follows one pattern, so a page issue doesn't invent its own:

- A static page uses `EditForm` and a form post, with no spinner: the answer is the page.
- Interactive Server only with a reason in the PR (ADR 003, "Must do").
- An interactive part shows `LoadingText`, then the list, `EmptyState` or `Alert`.
- A client call that a service can refuse returns `ClientResult<T>` (`Clients/ClientResult.cs`): ok with the value, or a problem with the status and the service's `code`, read by `ProblemDetailsReader`, the one place that parses problem details. The page shows `ErrorSentences.ForCode(result.Code)`, or `ForMembershipCode` for Membership's answer, because both services answer `ConcurrentChange` and each has its own sentence (#1095); an unknown or empty code gives the generic sentence (#730).

The worked example is [`Components/Pages/Membership/MyMembership.razor`](Components/Pages/Membership/MyMembership.razor): a static page that submits with `EditForm` and form posts, shows the confirmation and the failed state in `Alert` and the empty state in `EmptyState`. `MainLayout` wraps `@Body` in an `ErrorBoundary` that shows `ErrorSentences.PageFailed` in place of a page whose component throws.

## Pages: the shared classes (design v3)

The v3 style lives in `wwwroot/app.css`; a page uses its classes and adds no colours of its own:

- Page header: `PageHeading` for the one `h1`; a small caption over it or over a section is `<p class="label">`, and times, dates and counts are `time` or `.mono`.
- Buttons: `btn btn-primary` (black) for the page's one main action, `btn btn-secondary` for a second choice, `btn btn-outline-secondary` for undo (cancel a booking, leave the waitlist); the undo buttons that still use `btn-danger` or `btn-outline-danger` (MyMembership, MyReservations, StaffClassSessions) look the same. All are at least `--control-height` (44 px).
- Status chips: `<span class="chip chip-booked">` (also `chip-waitlist`, `chip-full`, `chip-pause`, `chip-cancelled`), always with the status word in it, never colour alone. Cobalt (`--fitlife-accent`) is only for what is the member's own, such as `chip-booked`.
- Colours and sizes come from the `:root` variables only, in `app.css` and in a page's `.razor.css` alike; in `app.css` a hex code outside `:root` fails `AppStylesheetTests`.

## Language in this context: where text lives (#732)

Danish UI text lives in one `<Feature>Texts` static class per feature folder (`Components/Pages/Account/AccountTexts.cs`, `Components/Pages/Membership/MembershipTexts.cs`, `Components/Pages/Staff/StaffTexts.cs`), with no i18n framework. Sentences that more pages share are in `ErrorSentences`, and status words in `MembershipStatusText`. A page's short labels and headings may stay in its markup. `UiTextAvoidTermsTests` fails when a `.razor` file's visible text or a `*Texts.cs` string uses a term from `GLOSSARY.md`'s Avoid column, and it names the file, the line and the term.

## Contracts and access

- OpenAPI: none; it serves pages, not an API.
- Who may open what: the `MemberPortal.Web` rows in [`docs/domain/ACCESS.md`](../../docs/domain/ACCESS.md).
- Events: none published or consumed.
- Postman: [`tests/postman/smoke/thin-slice.postman_collection.json`](../../tests/postman/smoke/thin-slice.postman_collection.json) checks the home page, `/hold`, `/log-ind` and `/bliv-medlem` after a deploy.

## Change here also touches

- New or changed page → an `ACCESS.md` row, the page's tests in `tests/MemberPortal.Web.Tests/` (bUnit), and the service endpoint behind it: that service's OpenAPI, `ACCESS.md` rows, Postman collection and `CONTEXT.md`.
- A service's response shape → its OpenAPI contract and the portal's clients, which call it through the gateway.
- New term → `GLOSSARY.md`. There is no `CONTEXT.md` here: the portal owns no model.
