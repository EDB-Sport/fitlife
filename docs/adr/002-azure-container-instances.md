# ADR 002: Production on Azure Container Instances, one container group

- **Status:** accepted
- **Date:** 2026-11-23
- **Deciders:** LucasTvilum (on [#1089](https://github.com/EDB-Sport/fitlife/issues/1089)), and the group members who agree on #1089 or approve its PR

## Context

The IT-arkitektur course runs the system on-premises with Docker Compose, and its cloud variant (module M15, `foodfactory.bicep`) uses several Azure Container Instances (ACI) container groups in a virtual network behind an Application Gateway. The project description says the solution runs container-based with monitoring, prefers a cloud solution, and needs links to the running functionality in the hand-in. The group pays with Azure for Students credit, which has to last from the first deploy through the exam in January. The Application Gateway has a fixed hourly cost that would use most of that credit (`docs/TECHNICAL_REFERENCE.md` section 9a).

## Decision

Production runs on **Azure Container Instances**, provisioned with **Bicep** in `deploy/azure/`, in **one container group with one public port**. Every container (Nginx, the services, the member portal, MongoDB, RabbitMQ, Vault, Loki, Grafana) runs in that group (`deploy/azure/modules/containers.bicep`). Only the entry point has a port on the group's public IP, 443. ADR 011 gives the reasons for ACI, Nginx and Vault as the PoC of the TO-BE target. The containers reach each other on `localhost`, each on its own port, with the addresses taken from configuration. Nginx terminates TLS on 443 with a Let's Encrypt certificate from its own ACME module ([ADR 013](013-tls-in-nginx-with-its-acme-module.md), which replaced the Caddy sidecar this ADR first chose). Data lives on Azure Files shares. Docker Compose stays the environment for laptops and CI.

`deploy.yml` deploys the released images from `main` only on request (#651: a person or `milestone-acceptance.yml` starts it, never a push or a release), after one member approves it on the `production` environment, logging in to Azure with OpenID Connect (OIDC), so no client secret is stored. That depends on the check below. To save the credit, a deploy never stays up: the run stops the container group 30 minutes after it started, and `azure-sweep.yml` stops anything left running every 12 hours.

## App registration check

OIDC from GitHub Actions needs a federated credential, usually on an app registration in Microsoft Entra ID. An Azure for Students subscription in a school tenant may not allow members to create app registrations (`docs/TECHNICAL_REFERENCE.md` section 9a).

**Result (checked 2026-11-24, [issue #1](https://github.com/EDB-Sport/fitlife/issues/1#issuecomment-7128552842)): not allowed, managed identity works.** A member with the subscription ran the steps below:

1. `az ad app create --display-name fitlife-oidc-check` was **refused** ("Insufficient privileges to complete the operation"). Nothing was created.
2. The tenant setting `allowedToCreateApps` is **`false`**.
3. A **user-assigned managed identity** with a federated credential **works**. It is the identity `fitlife-github-deploy`, with a federated credential for the repo's `production` environment and **Contributor** on `rg-fitlife-prod` (`deploy/azure/README.md`, "One-time setup"). Deploy run [45605293186](https://github.com/EDB-Sport/fitlife/actions/runs/45605293186) logged in to Azure with OIDC this way, with no secret stored.

The steps, kept for the record:

1. In the tenant of the Azure for Students subscription: `az login`, then `az ad app create --display-name fitlife-oidc-check`. If it succeeds, delete it again with `az ad app delete --id <appId>`.
2. If step 1 is refused, check the tenant setting: `az rest --method get --url https://graph.microsoft.com/v1.0/policies/authorizationPolicy --query defaultUserRolePermissions.allowedToCreateApps`.
3. If app registrations aren't allowed, try a **user-assigned managed identity** with a federated credential for the repo's `production` environment. It's an Azure resource in our own subscription, not a tenant object, and `azure/login` accepts it with the same OIDC settings. The role assignment on the resource group needs the Owner role on the subscription.

| Outcome | What `deploy.yml` does |
|---|---|
| App registration allowed | OIDC with an app registration, as planned |
| **Not allowed, managed identity works (the result)** | OIDC with the user-assigned managed identity; no secret stored |
| Neither works | One member runs the same `az deployment group create` from their machine, and CI only runs the smoke test. Recorded here as a deviation |

## Alternatives considered

- **Docker Compose on-premises, as in the course.** No cloud cost. Rejected: the project description prefers a cloud solution, and the hand-in needs public links that work until the exam.
- **The course's cloud variant: several container groups in a virtual network behind an Application Gateway.** Closer to a real production setup, with path-based routing and room for several instances. Rejected: the gateway's fixed hourly cost would use most of the Azure for Students credit before the January exam. The report describes it as the next step for scaling and resilience.
- **Azure Container Apps or AKS.** Autoscaling and managed ingress. Rejected: not taught in the course, so harder to explain line by line at the exam, and more to set up.

## Consequences

- Easier: the whole environment is rebuilt from the repo with one command, reviewed like code, and removed with `az group delete` after the exam. ACI bills per second while the containers run, and there is no gateway cost; stopped after each deploy, the group costs almost nothing between demos.
- Harder: one container group means no autoscaling and one failure domain. A group has CPU and memory limits per region, so the .NET containers get small requests, and a second group is needed if the total doesn't fit. Containers share `localhost`, so every .NET container needs its own port (`ASPNETCORE_HTTP_PORTS`), unlike compose. ACI gives no certificate, so Nginx gets one itself with its ACME module (ADR 013).
- Must do: keep the budget alert on the subscription (`deploy/azure/budget.bicep`), deploy on request whenever the running system has to be shown (a milestone acceptance, the hand-in links, the exam), and delete the resource group after the exam.
