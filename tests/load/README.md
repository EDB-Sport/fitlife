# Load test

`booking-reserve.js` is a [k6](https://grafana.com/docs/k6/latest/) test of the peak TO-BE-kontekst §5 describes (a new week opens): many members reserve one class session at the same moment (#981).

## What it does

1. **Setup:** the demo Admin schedules a class session with `CAPACITY` seats (20), and `MEMBERS` new members (100) each sign up, log in and join, one at a time.
2. **The burst:** every member reserves that class session once, all at the same time, through the gateway.
3. **Teardown:** it reads the class session from the class schedule and counts the reserved seats.

The numbers are constants at the top of the script.

## When it fails

| Threshold | Rule |
|---|---|
| `reservations_made`, `stored_reservations` | At least 1, and never more than `CAPACITY` (TO-BE-kontekst §8: bookings never exceed the capacity) |
| `server_errors` | No 5xx. In setup and teardown any unexpected status fails the run too |
| `unexpected_answers` | A refusal is 409 `ClassSessionFull` or `ConcurrentChange`, nothing else |
| `http_req_duration{name:reserve}` | p95 of the reserve call under 2 s (TO-BE-kontekst §5) |
| `http_reqs{name:reserve}` | Every member's call was sent |

`ConcurrentChange` means another reservation saved first, twice in a row (#245). The member can try again, so a burst may leave seats free: the test checks that no seat is sold twice, not that every seat is sold.

## Running it

In GitHub: **Actions → load-test → Run workflow**, or `gh workflow run load-test.yml --ref <branch>`. GitHub only offers this once the workflow file is on the default branch. The workflow (`.github/workflows/load-test.yml`) starts the compose stack, runs the script with the pinned `grafana/k6` image and stops the stack. It is not a required check.

The numbers are on the run's summary page: reservations, refusals, 5xx answers, p95 of the reserve call and reserve requests per second (the calls divided by the time from the first sent to the last answered). The artifact `load-test-summary` holds them as `summary.md`, and everything k6 measured as `summary.json`.

**What the numbers say:** the runner runs the whole stack and k6 on the same machine, with one instance of each service. They show how that stack handles the burst, not what the production deployment can take.

The script writes accounts and a class session to the stack it runs against, and uses the demo passwords from `tests/postman/environments/ci.postman_environment.json` on `http://localhost:8080`. Don't run it against a stack whose data you want to keep.
