---
name: UI page
about: One page or component in the member portal, reviewable in one sitting
labels: feature
---

## Behaviour
<!-- What the person sees and can do on the page, in glossary terms. Which service owns the rule behind it. -->

## Acceptance criteria
<!-- Fill in each line; delete one only if the page really has no such thing, and say why. -->
- [ ] Red first: bUnit tests in `tests/MemberPortal.Web.Tests`, one per component state below, with the client faked
- [ ] Route `/<path>`; `[Authorize]` (or the policy) on the class in `.razor.cs`, or "open to everyone"
- [ ] The call it sends: `<METHOD> api/<service>/<path>`, and what each answer leads to (2xx, 4xx with `code`, error or nothing)
- [ ] Each sentence the person can see, in Danish, listed here word for word (headings, buttons, confirmations, errors)
- [ ] Each state and its test: data, empty (`EmptyState`), loading (`LoadingText`, interactive parts only) and failed (`Alert`)
- [ ] Integration test `<Page>_WithoutLogIn_RedirectsToLogInd` in `tests/MemberPortal.Web.IntegrationTests`, if the page needs a log-in
- [ ] Each form posts through the real pipeline in an integration test, with the antiforgery token
- [ ] The records match `contracts/openapi/<service>.json`
- [ ] A row in `docs/domain/ACCESS.md`

## Glossary terms touched
<!-- Existing terms from GLOSSARY.md, and any new ones this issue introduces. -->

## Service / bounded context
`MemberPortal.Web`, a channel (CONTEXT-MAP section 3). It calls:

## Watch out
- The page renders statically unless the PR gives a reason (ADR 003): the bearer handler needs `HttpContext`.
- A form must be on the page of the POST that submits it. Don't render it only while the item is listed: a second POST for an item that is gone gets 400. Use one always-rendered form per action, with the id as the button's value.
- A button does what its label says. Don't decide "give or take" from the state at POST time: a repeated POST flips it.
- Logic in `.razor.cs`, not `@code`. Dates through `DanishDateTime`. Sentences that come from a service's `code` go through `ErrorSentences`.
