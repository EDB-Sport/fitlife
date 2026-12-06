# NotificationService: notes for agents

Repo-wide rules: root `AGENTS.md`, `docs/METHODOLOGY.md` and `docs/PR_RULES.md`. This file says where Notification's facts live.

## What it owns

The Notification context (supporting subdomain): notifications to members about what happened in Booking and Membership. The model and its terms: [`CONTEXT.md`](CONTEXT.md). Its place in the map: [`docs/domain/CONTEXT-MAP.md`](../../docs/domain/CONTEXT-MAP.md) sections 3 and 5.

## Commands

- Unit tests: `dotnet test tests/NotificationService.Tests -c Release`.
- Integration tests: `dotnet test tests/NotificationService.IntegrationTests -c Release` (needs Docker, for Testcontainers and RabbitMQ).
- Run in the stack, from `deploy/compose/`: `docker compose up -d --wait notification-svc`; the gateway serves it at http://localhost:8080/api/notification/.
- Compose name: `notification-svc` (also Loki's `app` label and Vault's `secret/notification-svc`).

## Contracts and access

- OpenAPI: [`contracts/openapi/notificationservice.json`](../../contracts/openapi/notificationservice.json) (it documents `GET /notifications` and `GET /notifications/mine`; `/health` is not in the document). `dotnet build -c Release` regenerates it; commit it (`tools/ci/check-contracts.sh`).
- Who may call what: the `NotificationService` rows in [`docs/domain/ACCESS.md`](../../docs/domain/ACCESS.md) (`GET /notifications?memberId={id}`, and `GET /notifications/mine` for Medlem).
- Events: consumes Booking's `ReservationMade`, `ReservationCancelled`, `ClassSessionCancelled` and `ClassSessionChanged`, and Membership's `MembershipPaused`, `MembershipCancelled`, `MembershipCancellationWithdrawn`, `PaymentFailed` and `PaymentDeadlinePassed`, subscribed in `Program.cs`; schemas in [`contracts/events/`](../../contracts/events/README.md). Publishes none.
- Postman: [`tests/postman/services/notification.postman_collection.json`](../../tests/postman/services/notification.postman_collection.json).

## Change here also touches

- New or changed event consumer → a row in `docs/domain/CONTEXT-MAP.md` section 5, the schema in `contracts/events/`, the integration event in [`libs/FitLife.Messaging/Events/`](../../libs/FitLife.Messaging/Events/), the subscriber with its integration test, and both contexts' `CONTEXT.md`.
- New or changed endpoint → regenerate `contracts/openapi/notificationservice.json`, add or change an `ACCESS.md` row, add or update the Postman collection, update `CONTEXT.md`.
- Channels (SMS, e-mail, push) are external and only logged in the PoC; their formats stay outside this context.
- New term → `GLOSSARY.md` and `CONTEXT.md`.
