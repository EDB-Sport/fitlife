# ADR 012: Identity sends e-mail over SMTP, through Mailpit in compose and Azure Communication Services in production

- **Status:** proposed
- **Date:** 2026-12-03
- **Deciders:** albertarnason; one more group member agrees in the review of #1097

## Context

"Glemt adgangskode" (#1097) mails a Nulstillingslink to the address of a Konto. The group decided on 2026-12-02 that it is real mail, not a fake inbox, so production needs a mail provider and its secret. At the same time:

- the tests must not send mail: they use a faked mail sender (`RecordingPasswordResetMailSender`);
- the compose stack must run on a laptop and in CI without an account at any provider, and without mail leaving the machine;
- secrets live in Vault (course rule #9), never in code or committed files;
- production runs on Azure Container Instances with Azure for Students credit ([ADR 002](002-azure-container-instances.md), [ADR 011](011-to-be-target-and-the-poc.md)).

## Decision

Identity sends the mail over **SMTP with MailKit** (`src/IdentityService/Mail/SmtpPasswordResetMailSender.cs`). Only the settings differ between environments:

| Where | SMTP server | Log-in |
|---|---|---|
| Tests | none: the API tests use `RecordingPasswordResetMailSender`; `SmtpPasswordResetMailSenderTests` sends to a Mailpit container | – |
| compose | **Mailpit** (`mailpit` in `deploy/compose/infrastructure.yml`), a local mail catcher on port 1025; its web inbox is on `MAILPIT_HOST_PORT` | none (`Smtp:Security` `None`, no `Smtp:Username`) |
| Azure (production) | the **SMTP relay of Azure Communication Services Email** (`smtp.azurecomm.net`, port 587, `StartTls`) | `Smtp:Username` from the ACS resource; `Smtp:Password` from Vault |

**Where the secret lives:** the SMTP password is a secret of the GitHub environment `production`. `deploy.yml` will pass it as a secure Bicep parameter to the Vault container, whose seed script (`deploy/compose/vault/seed.sh`) writes it into `secret/identity-svc` as `Smtp:Password`, the same way as `JWT_SIGNING_KEY` reaches `Jwt:SigningKey` ([`TECHNICAL_REFERENCE.md`](../TECHNICAL_REFERENCE.md) section 9a). Identity reads it from Vault at startup, like its other secrets. The other `Smtp:*` settings and `PasswordReset:LinkPage` are not secret and are environment variables on the container.

## Alternatives considered

- **The ACS Email SDK (`Azure.Communication.Email`) instead of SMTP.** Rejected: the code would then speak a different protocol in compose and in production, so compose would need either a second sender or a real ACS resource. With SMTP the same code path runs against Mailpit and against ACS.
- **Another SMTP provider (SendGrid, Mailgun, a Gmail account).** Possible with only new settings, because the code is plain SMTP. ACS is chosen because it lives in the same Azure subscription and is paid from the same credit, with no extra account for the group.
- **A fake inbox in production (show the link on the page or in the logs).** Rejected by the group on 2026-12-02: the link must reach the person by real e-mail.
- **No catcher in compose (log the mail).** Rejected: Mailpit shows the real mail, so a person can follow the link end to end, and it costs one small container (128 MB).

## Consequences

- Easier: one sender, tested against a real SMTP server (Mailpit in Testcontainers); swapping the provider is a change of settings, not of code.
- Harder: production needs an ACS resource with a verified sender domain and an SMTP user, which only a person can create in Azure.
- Must do (owner, in Azure and GitHub, a follow-up of #1097): create the ACS Email resource and its SMTP user, add the secret to the `production` environment, and wire it through `deploy.yml`, `deploy/azure/main.bicep`, `modules/containers.bicep` and the Vault seed script. Until then the Azure stack has no `Smtp:*` settings (`tools/ci/compose-azure-env.sh` lists them as local-only), and `POST api/identity/password-reset` there still answers 202, but the send fails and is only logged (`CreatePasswordResetLinkHandler`).
