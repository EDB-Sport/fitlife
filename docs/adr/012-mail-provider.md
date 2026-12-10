# ADR 012: Identity sends e-mail over SMTP, through Mailpit in compose and a Gmail account in production

- **Status:** accepted (2026-12-09)
- **Date:** 2026-12-03
- **Deciders:** albertarnason; LucasTvilum (the Gmail decision on #1285, and approved PR #1347, which closed #1097)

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
| Azure (production) | **Gmail SMTP** of a group account (`smtp.gmail.com`, port 587, `StartTls`), decided on #1285 on 2026-12-09 | `Smtp:Username` from the `production` variable `SMTP_USERNAME` (the account's address, not committed); `Smtp:Password`, an app password of the account, from the `production` secret `SMTP_PASSWORD` through Vault |

**Where the secret lives:** the SMTP password is the secret `SMTP_PASSWORD` of the GitHub environment `production`. `deploy.yml` passes it as a secure Bicep parameter to the Vault container, whose seed script (`deploy/compose/vault/seed.sh`) writes it into `secret/identity-svc` as `Smtp:Password`, the same way as `JWT_SIGNING_KEY` reaches `Jwt:SigningKey` ([`TECHNICAL_REFERENCE.md`](../TECHNICAL_REFERENCE.md) section 9a). Identity reads it from Vault at startup, like its other secrets. The other `Smtp:*` settings and `PasswordReset:LinkPage` are not secret and are environment variables on the container.

## Alternatives considered

- **The ACS Email SDK (`Azure.Communication.Email`) instead of SMTP.** Rejected: the code would then speak a different protocol in compose and in production, so compose would need either a second sender or a real ACS resource. With SMTP the same code path runs against Mailpit and against any SMTP provider.
- **The SMTP relay of Azure Communication Services Email (`smtp.azurecomm.net`).** Rejected on #1285 (2026-12-09): its SMTP log-in needs an Entra app registration (the username names the app, the password is its client secret), and the school tenant blocks them (`allowedToCreateApps` is `false`, the same block as [ADR 002](002-azure-container-instances.md)); a managed identity has no password to log in with. A Gmail account with an app password needs no Azure resource, its mail is signed so it does not land in spam, and about 500 mails a day is enough for the PoC.
- **Another SMTP provider (SendGrid, Mailgun) or ACS later.** Possible with only new settings, because the code is plain SMTP.
- **A fake inbox in production (show the link on the page or in the logs).** Rejected by the group on 2026-12-02: the link must reach the person by real e-mail.
- **No catcher in compose (log the mail).** Rejected: Mailpit shows the real mail, so a person can follow the link end to end, and it costs one small container (128 MB).

## Consequences

- Easier: one sender, tested against a real SMTP server (Mailpit in Testcontainers); swapping the provider is a change of settings, not of code.
- Harder: production depends on one group Gmail account and its app password; only a person can create or rotate them.
- Done (owner, 2026-12-09, on #1285): the Gmail account with 2-Step Verification and an app password, the `production` secret `SMTP_PASSWORD` and the `production` variable `SMTP_USERNAME`.
- Done (#1285): `deploy.yml` passes `SMTP_USERNAME` and `SMTP_PASSWORD` to `deploy/azure/main.bicep`; `modules/containers.bicep` gives `identity-svc` the Gmail settings and `PasswordReset__LinkPage` on the public address, and Vault the password, which `deploy/compose/vault/seed.sh` writes into `secret/identity-svc`. `deploy/azure/topology.test.sh` (check 22) and `tools/ci/compose-azure-env.sh` check it.
- Must do (a person, after the next deploy): ask for a reset of a real address on the public URL and record on #1285 that the mail arrived.
