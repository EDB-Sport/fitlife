# ADR 011: The TO-BE-kontekst is the target architecture, the repo is the PoC

- **Status:** accepted (2026-12-02)
- **Date:** 2026-12-02
- **Deciders:** LucasTvilum (answer on #201) and albertarnason (approved PR #1042, whose merge closed #201)

## Context

The group's TO-BE-kontekst (§1, on the group's Drive) and the repo name different technology for the same three parts (#201):

| Part | TO-BE-kontekst §1 | The repo (the PoC) |
|---|---|---|
| Where it runs | Azure Container Apps | Azure Container Instances, one container group ([ADR 002](002-azure-container-instances.md)) |
| API gateway | YARP or Ocelot | Nginx, one template for compose and Azure (`deploy/compose/nginx/default.conf.template`) |
| Secrets | Azure Key Vault | HashiCorp Vault in dev mode (`libs/FitLife.Configuration`, #17) |

The report, the ADRs and the running PoC must not contradict each other, and an examiner can ask why the PoC differs from the TO-BE-kontekst.

## Decision

Keep both and say why. The TO-BE-kontekst describes the **target architecture** for a production FitLife Digital. The repo is the **PoC**, and it uses what the IT-arkitektur course teaches, at a cost the Azure for Students credit covers. Each difference has its reason:

- **Azure Container Instances, not Container Apps.** ACI is the course's cloud variant (module M15), and one container group has no fixed gateway cost ([ADR 002](002-azure-container-instances.md)). Container Apps gives autoscaling and managed ingress, which a production setup with real load needs.
- **Nginx, not YARP or Ocelot.** The gateway only routes `/api/<context>/` to each service, sets `X-Correlation-ID` and limits log-in per client address. One Nginx template does that in compose and in Azure, with no C# project to build, test and deploy. YARP or Ocelot fit when the gateway needs .NET logic, such as token exchange or aggregating calls.
- **HashiCorp Vault, not Azure Key Vault.** The course's rule is that secrets live in Vault, and the same Vault runs on a laptop, in CI and in Azure. In dev mode its secrets live in memory and are seeded on every start. A production setup would use Azure Key Vault, with each container's managed identity reading only its own secrets (`deploy/compose/README.md`, "Vault"; `deploy/azure/README.md`, "Vault in production").

The TO-BE-kontekst is not changed. The report points to this ADR for the three differences.

## Alternatives considered

- **Correct the TO-BE-kontekst to the PoC** (ACI, Nginx, HashiCorp Vault). Rejected: the TO-BE-kontekst would then describe the PoC instead of the target, and lose the production direction the report argues for.
- **Correct the repo to the TO-BE-kontekst.** New Bicep for Container Apps, a gateway project in C#, a Key Vault client instead of `libs/FitLife.Configuration`, the deploy workflow and the topology check. Rejected: none of it is built, it isn't taught in the course, and the hand-in is on 18 December 2026.

## Consequences

- Easier: nothing in the repo changes, and the report has one place that names each difference and its reason.
- Harder: the report must keep the words "target" and "PoC" apart when it describes hosting, the gateway and secrets.
- Done: the group agreed on #201 (PR #1042), so this ADR is `accepted`. [ADR 002](002-azure-container-instances.md) is `accepted` too.
