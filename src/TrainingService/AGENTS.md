# TrainingService: notes for agents

Repo-wide rules: root `AGENTS.md`, `docs/METHODOLOGY.md` and `docs/PR_RULES.md`. This file says where Training's facts live.

## What it owns

The Training context: personal training with a Træner (PT-forløb, Træningspas, Samtykke, and the trainer's ledige tider). The model and its terms: [`CONTEXT.md`](CONTEXT.md). Its place in the map: [`docs/domain/CONTEXT-MAP.md`](../../docs/domain/CONTEXT-MAP.md). Since #1109 the service runs; #1110 added the Træner's ledige tider, and #1112 a member's Samtykke and the log of helbredsdata reads, and #1331 the PT-forløb a Træner starts with a member. The other features of the milestone "v1.1.0 Træner og personlig træning" build on it.

## Commands

- Unit tests: `dotnet test tests/TrainingService.Tests -c Release`.
- Integration tests: `dotnet test tests/TrainingService.IntegrationTests -c Release`. The Samtykke endpoint tests run on in-memory stores and a fake Membership; the calendar tests and the MongoDB store tests (`Repositories/`) start a MongoDB container, so they need Docker (`MONGO_IMAGE=mongo:8.2` on the kernels in `deploy/compose/README.md`).
- Run in the stack, from `deploy/compose/`: `docker compose up -d --wait training-svc`; the gateway serves it at http://localhost:8080/api/training/.
- Compose name: `training-svc` (also Loki's `app` label, Vault's `secret/training-svc` and the MongoDB user of the `training` database).

## Contracts and access

- OpenAPI: [`contracts/openapi/trainingservice.json`](../../contracts/openapi/trainingservice.json). `dotnet build -c Release` regenerates it; commit it (`tools/ci/check-contracts.sh`).
- Who may call what: the `TrainingService` rows in [`docs/domain/ACCESS.md`](../../docs/domain/ACCESS.md): the three `available-times` endpoints for Træner and Admin (#1110), the Samtykke endpoints (#1112) and the `training-programs` endpoints (#1331).
- Events: none published or consumed yet.
- Membership: `GET members/by-account/{accountId}` tells who the member behind a request is (`Membership:BaseUrl`, `Membership:Resilience`).

## Change here also touches

- New or changed endpoint → regenerate `contracts/openapi/trainingservice.json`, add or change an `ACCESS.md` row, update `CONTEXT.md`.
- New event → `docs/domain/CONTEXT-MAP.md` section 5, the schema in `contracts/events/` and the integration event in `libs/FitLife.Messaging/Events/`.
- New term → `GLOSSARY.md` and `CONTEXT.md`.
