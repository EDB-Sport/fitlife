# Architecture Decision Records

One file per decision, numbered `NNN-short-title.md`, copied from [`000-template.md`](000-template.md). An ADR is added in the PR that makes the decision.

Planned first ADRs (step 1 of the setup plan, now history in `../legacy/`):

| ADR | Decision |
|---|---|
| [001-monorepo](001-monorepo.md) | All services in one repo, instead of the course's one repo per service |
| [002-azure-container-instances](002-azure-container-instances.md) | Production on Azure Container Instances, one container group |
| [003-blazor-render-mode](003-blazor-render-mode.md) | Static and Interactive Server, not WebAssembly |
| [004-pinned-image-versions](004-pinned-image-versions.md) | Pinned image versions instead of the course's `latest` |
| [005-nunit](005-nunit.md) | NUnit (IT-arkitektur) instead of Agil udvikling's MSTest (proposed) |
| [006-kanban-and-review-signoff](006-kanban-and-review-signoff.md) | Kanban flow with milestones instead of Scrum sprints, and review signoff instead of pair programming (proposed) |
| [007-bounded-contexts](007-bounded-contexts.md) | The bounded contexts, and why the system is cut this way |
| [008-mcp-server-in-the-poc](008-mcp-server-in-the-poc.md) | The PoC shows the MCP server as a small channel with fixed guardrails |
| [009-log-in-and-roles](009-log-in-and-roles.md) | Our own `IdentityService` issues a JWT, every service checks it, closed by default, with the roles checked in the backend |
| [010-ui-pattern](010-ui-pattern.md) | One member portal for members and staff through the gateway, and why not micro frontends or a BFF per channel (proposed) |
| [011-to-be-target-and-the-poc](011-to-be-target-and-the-poc.md) | The TO-BE-kontekst is the target architecture and the repo is the PoC: ACI, Nginx and HashiCorp Vault, each with its reason |
| [012-mail-provider](012-mail-provider.md) | Identity sends e-mail over SMTP: Mailpit in compose, a group Gmail account in production, its app password from the `production` environment into Vault |
| [013-tls-in-nginx-with-its-acme-module](013-tls-in-nginx-with-its-acme-module.md) | Nginx terminates TLS in Azure with its own ACME module over TLS-ALPN-01 on 443, replacing ADR 002's Caddy sidecar (proposed) |
