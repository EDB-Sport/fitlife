# TrainingService: notes for agents

Repo-wide rules: root `AGENTS.md`, `docs/METHODOLOGY.md` and `docs/PR_RULES.md`. This file says where Training's facts live.

## What it owns

The Training context: personal training with a Træner (PT-forløb, Træningspas, Samtykke, and the trainer's ledige tider). The model and its terms: [`CONTEXT.md`](CONTEXT.md). Its place in the map: [`docs/domain/CONTEXT-MAP.md`](../../docs/domain/CONTEXT-MAP.md). Since #1109 the service has `/health`, and since #1110 the Træner's ledige tider; the features of the milestone "v1.1.0 Træner og personlig træning" (#1110 onwards) build on it.

## Commands

- Unit tests: `dotnet test tests/TrainingService.Tests -c Release`.
- Integration tests: `dotnet test tests/TrainingService.IntegrationTests -c Release` (the calendar tests start a MongoDB container, as Booking's do).
- Run in the stack, from `deploy/compose/`: `docker compose up -d --wait training-svc`; the gateway serves it at http://localhost:8080/api/training/.
- Compose name: `training-svc` (also Loki's `app` label, Vault's `secret/training-svc` and the MongoDB user of the `training` database).

## Contracts and access

- OpenAPI: [`contracts/openapi/trainingservice.json`](../../contracts/openapi/trainingservice.json). `dotnet build -c Release` regenerates it; commit it (`tools/ci/check-contracts.sh`).
- Who may call what: the `TrainingService` rows in [`docs/domain/ACCESS.md`](../../docs/domain/ACCESS.md): the three `available-times` endpoints, for Træner and Admin (#1110).
- Events: none published or consumed yet.

## Change here also touches

- New or changed endpoint → regenerate `contracts/openapi/trainingservice.json`, add or change an `ACCESS.md` row, update `CONTEXT.md`.
- New event → `docs/domain/CONTEXT-MAP.md` section 5, the schema in `contracts/events/` and the integration event in `libs/FitLife.Messaging/Events/`.
- New term → `GLOSSARY.md` and `CONTEXT.md`.
