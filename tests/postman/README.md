# Postman collections

Run by Newman (`docs/METHODOLOGY.md` section 7). Layout from `docs/TECHNICAL_REFERENCE.md` section 6:

```
services/<service>.postman_collection.json         API tests, one per service: happy path + at least one error case per endpoint
services/mcp-server.postman_collection.json       the MCP server over /mcp: the tool list is exactly contracts/mcp/tools.json, the class schedule, reserve_seat without confirm changes nothing (list_my_reservations after it), reserve_seat without the write scope (the Træner demo account), an unknown tool, and no text/event-stream
integration/<a>-<b>.postman_collection.json         two or more services working together
mocks/<system>.mock.postman_collection.json         saved examples that back a Postman Mock Server
mocks/<system>.mock-tests.postman_collection.json   API tests against that mock server
e2e/log-in-and-roles.postman_collection.json        create an account → log in → an Admin makes it Træner and takes it back
e2e/booking-flow.postman_collection.json            log in → find a class session → reserve → see it → cancel; also after each Azure deploy, right after smoke/thin-slice (#944)
e2e/waitlist-flow.postman_collection.json           member A on the waitlist of a full class session → B cancels → A has the seat → the delivery log has A's ReservationMade
smoke/thin-slice.postman_collection.json            after each Azure deploy: HTTPS gateway, Booking, Membership, Identity, Notification and Training, the MCP server's tool list on /mcp, the log-in of the Medlem demo account, Booking's class schedule (a read from its database), the member portal's home page and its pages /hold, /log-ind and /bliv-medlem (all skipped while it has no release)
environments/local|ci|azure.postman_environment.json
```

Secrets never go in an environment file. They go in GitHub Actions secrets. The demo accounts' passwords in `local` and `ci` are not secrets. They are made-up values, the same as in `deploy/compose/.env.example`, and they only open a stack that was seeded with them.

## Mock server: account registration

Creating accounts isn't built yet, so a Postman Mock Server stands in for it. Services and the UI can be built against it now.

| Request | Example (`x-mock-response-name`) | Response |
|---|---|---|
| `POST /accounts` | `account-created` | 201, the new account and a `Location` header |
| `POST /accounts` | `account-invalid` | 400, ProblemDetails with the invalid fields in `errors` |
| `POST /accounts` | `account-email-taken` | 409, ProblemDetails |
| `GET /accounts/{id}` | `account-found` | 200, the account (never the password) |
| `GET /accounts/{id}` | `account-not-found` | 404, ProblemDetails |

Without the header, Postman picks the example that best matches the request.

**Create the mock server once** (it lives in a Postman account, so a person does this):
1. In Postman: **Import** → `mocks/account-registration.mock.postman_collection.json`.
2. Right-click the collection: **More → Create mock server**. Name it `FitLife account registration`, leave **Make mock server private** unticked (the data is made up, so CI needs no Postman API key), and create it.
3. Copy the mock URL (`https://<id>.mock.pstmn.io`) and put it in `accountRegistrationMockUrl` in all three files in `environments/`.

The mock server exists: `https://688e6cb8-8645-488f-922d-b533f91aec84.mock.pstmn.io` (in Lucas's Workspace). The steps above are only needed if it is ever recreated.

In CI the mock tests run against the local mock server in compose (`environments/ci`, `http://localhost:8090`), and once more against this public one, which only warns on a failure (`deploy/compose/README.md`, "Mock server", #279).

A service that calls the mock gets the URL through configuration, never in code, e.g. `AccountRegistration__BaseUrl=https://<id>.mock.pstmn.io`.

When you change the mock: edit the examples in Postman, export the collection (v2.1) over the file in `mocks/`, run `tools/ci/mock-mappings.sh --write` for the local mock server, and update the mock tests to match. The tests assert status codes, headers and bodies, never response times: the mock server is on the internet, so its timing depends on the network, not on our code (`tools/ci/api-tests.test.sh` checks this, #135). Watch the Postman plan's monthly mock-call limit. If it gets tight, run the mock tests on PRs only.

## Mock server: payment provider

The payment provider is outside FitLife Digital (CONTEXT-MAP section 2), so a Postman Mock Server stands in for it (#174). Membership calls it through its anticorruption layer, `src/MembershipService/PaymentProvider/PaymentProviderClient.cs`, the only class that knows the provider's field names (`customer_reference`, `amount_minor`, `outcome`, `decline_code`).

| Request | Example (`x-mock-response-name`) | Response |
|---|---|---|
| `POST /v1/charges` | `charge-approved` | 201, `outcome: approved`. Membership: the fee is paid, the membership stays Aktiv |
| `POST /v1/charges` | `charge-declined` | 402, `outcome: declined` with a `decline_code`. Membership: Betaling mangler |
| `POST /v1/charges` | `provider-error` | 503, `error`. Membership: Betaling mangler, since the fee isn't paid |

The mock answers whatever `amount_minor` it is sent. The examples show a full month, 35000 (350 kr.), as the monthly charge on the 1st sends; the first fee at Indmeldelse is pro rata, e.g. 1129 (11,29 kr.) on 31 January (#1294).

In compose, Membership charges through the local mock server (`PaymentProvider__BaseUrl`, #279), which serves these examples; without a header it answers `charge-approved`. Azure's Membership charges through the Postman Mock Server (#762).

**The mock server exists**, public, in Jesper's Postman workspace "FitLife Digital". Its URL is not committed: no collection calls this mock, so no file in `environments/` needs it. Without the `x-mock-response-name` header it answers `provider-error` (503), so Azure's Membership sends `charge-approved` by default (`PaymentProvider__MockResponseName`).

The steps below are for a person. Steps 1 and 2 are only needed if the mock is ever recreated:

1. Follow steps 1 and 2 under "Mock server: account registration", with `mocks/payment-provider.mock.postman_collection.json` and the name `FitLife payment provider`.
2. Check the example Membership asks for: `curl -i -X POST -H 'x-mock-response-name: charge-approved' https://<id>.mock.pstmn.io/v1/charges` answers 201 with `"outcome": "approved"`.
3. Set the GitHub **repository variable** `PAYMENT_PROVIDER_MOCK_URL` to the mock URL, without a path (Settings → Secrets and variables → Actions → Variables), and deploy.

Until the variable is set, Azure's Membership gets no address and the monthly charge is off, so a join there fails (`deploy/azure/README.md`).

## Running

```bash
npx newman run tests/postman/mocks/account-registration.mock-tests.postman_collection.json \
  -e tests/postman/environments/local.postman_environment.json
```

Every collection against the compose stack, the way CI runs it (needs Docker and `npm install --global newman newman-reporter-htmlextra`):

```bash
tools/ci/api-tests.sh
```

It starts the stack from `deploy/compose/`, runs `services/`, `integration/`, `e2e/` and the `mocks/*.mock-tests.*` collections with `environments/ci` and the `cli`, `junit` and `htmlextra` reporters, and stops the stack again. The reports go to `newman-reports/`. The `api-tests` CI job uploads them as evidence (issue #22).

After the collections it stops Membership, which proves TO-BE-kontekst §5 "Robust" (a failure in one service doesn't stop booking): the class schedule still answers, reserving answers 503 `MembershipUnavailable`, and after Membership is started the same reservation answers 201 (#979).
