# Identity (`src/IdentityService/`)

> From `docs/templates/CONTEXT.md`. Keep it under about 80 lines, and update it in the same PR that changes the model.
> **Status: accounts, tokens, demo accounts the list of accounts and the role Træner (#233, #234, #235, #237, #364, #365).** `POST /accounts` creates an account with the role Medlem. `POST /tokens` logs in and gives a JWT with the account's id and roles. `GET /accounts` lists every account for an Admin and the members for a Træner (#894). An Admin gives or takes the role Træner with `PUT` and `DELETE /accounts/{id}/roles/traener`. With `Seed:DemoAccounts` true, one demo account per role is seeded after start-up. The context map (`docs/domain/CONTEXT-MAP.md`) is decided in ADR 007.

## Purpose

Log-in, roles and tokens for FitLife Digital: the generic subdomain "Identity and access" (CONTEXT-MAP sections 2 and 3), built simply ourselves with JWT. Small in the PoC: test users and roles.

## Language in this context

The rows are in `GLOSSARY.md`; this is the part Identity uses.

| Term | Meaning here | In code |
|---|---|---|
| Konto | The log-in identity of a person: e-mail address (the log-in name), password hash and roles | `Account` |
| Rolle | What an account may do: Medlem, Træner or Admin, carried as a claim in the token. Træner and Admin bring Medlem with them: staff are always members (#1140, `Account.IsStaff`) | `Role` |
| Personale | The people who run the centre: an account with the role Træner or Admin. Admin may do everything Træner may. Policy in code: `TraenerOrAdmin` (see GLOSSARY.md) | `Staff` |
| Demo-konto | A test account, one per role, that Identity seeds for the demo and the Postman collections (#237) | `DemoAccountSeeder` |
| Log ind | A person gives the e-mail address and the password of their account and gets a token | `LogInCommand` |
| Nulstillingslink | A link, sent by e-mail to the address of a Konto, that sets a new password for that account once, within 1 hour (#1097). Identity keeps only the hash of its token | `PasswordResetLink` |
| Token | The signed JWT a log-in gives: the account id (`sub`) and its roles as claims, checked by every service | `TokenWriter` |

Words from other contexts that we do **not** use here:

- *"User", "Login"*: here it is always a `Konto` (`Account`). The `Medlem` belongs to Membership, which keeps the account's id from the token (CONTEXT-MAP section 3, "Sign-up takes two steps").

## Aggregates

**`Account`** (aggregate root, `Domain/Account.cs`) with its `Role`s (value object, `Domain/Role.cs`). Stored by `IAccountRepository` (`Application/`), implemented by `MongoAccountRepository` (`Repositories/`, the only code that uses `MongoDB.Driver`).

**`PasswordResetLink`** (aggregate root, `Domain/PasswordResetLink.cs`, #1097): a Nulstillingslink for one account. Stored by `IPasswordResetLinkRepository` (`Application/`), implemented by `MongoPasswordResetLinkRepository` (`Repositories/`).

| Rule | Test |
|---|---|
| A new account has the role Medlem | `AccountTests.Create_WithAnEmailAndAPasswordHash_HasRoleMedlem` |
| A demo account has exactly the one role it is created with | `AccountTests.Create_WithARole_HasOnlyThatRole` |
| An account has an e-mail address and a password hash, never the password | `AccountTests.Create_WithoutAPasswordHash_Throws`, `Create_WithoutAnEmail_Throws` |
| Giving a role the account has changes nothing (#365) | `AccountRoleTests.GiveRole_ARoleItHas_ChangesNothing` |
| An account always keeps at least one role: taking its last role is rejected (#365) | `AccountRoleTests.TakeRole_TheLastRole_IsRejected` |
| A role is exactly Medlem, Træner or Admin, with the glossary's names | `RoleTests.All_IsMedlemTraenerAndAdmin_WithTheGlossaryNames`, `FromName_WithAnotherName_Throws` |
| The names of `Role.All` are the role claim values of `FitLifeRoles`, so Identity and the library can't drift | `RoleTests.Role_All_MatchesFitLifeRoles` |
| A new password replaces the hash, and only the hash; a missing hash is rejected and the old one stays (#1195) | `AccountPasswordTests.SetPasswordHash_KeepsTheNewHash`, `SetPasswordHash_WithoutAHash_ThrowsAndKeepsTheOldOne` |
| E-mail addresses that differ only in letter case are the same e-mail address; a unique index guards it | `MongoAccountRepositoryTests.AddAsync_WithTheSameEmailInAnotherLetterCase_IsRejected`, `FindByEmailAsync_WithAnotherLetterCase_ReturnsTheAccount` |
| A Nulstillingslink keeps the SHA-256 hash of its token, never the token (#1097) | `PasswordResetLinkTests.Create_KeepsTheHashOfTheToken_NeverTheToken` |
| A Nulstillingslink expires 1 hour after it was made; an expired link stays unused | `PasswordResetLinkTests.Create_ExpiresOneHourLater`, `Use_AnHourOrMoreLater_IsExpiredAndStaysUnused` |
| A Nulstillingslink is used once, also when two requests race for it | `PasswordResetLinkTests.Use_ASecondTime_IsAlreadyUsed`, `MongoPasswordResetLinkRepositoryTests.SaveUsedAsync_WhenTheStoredLinkWasUsedBefore_AnswersFalseAndKeepsTheFirstUse` |

## Commands, queries and events

| Kind | Name | Endpoint | What it does |
|---|---|---|---|
| Command | `CreateAccountCommand` (`CreateAccountHandler`) | `POST /accounts` | Hashes the password with `PasswordHasher<Account>` and stores a new account with the role Medlem. `EmailAlreadyTaken` (409) when another account has the e-mail address in any letter case. The password and the hash are never in a response or a log line |
| Command | `LogInCommand` (`LogInHandler`) | `POST /tokens` | Checks the password against the stored hash and, with `TokenWriter`, signs a JWT with the `FitLifeJwt` values: `sub` = the account's id, one `role` claim per role, for a Medlem a `scope` claim with `reservations:read reservations:write` (#977, checked by the MCP server), valid for 60 minutes from `TimeProvider`'s now. An unknown e-mail address and a wrong password give the same 401. The key is read from `Jwt:SigningKey` when a token is written, so the service starts without one |
| Query | `GetAccountsQuery` (`GetAccountsHandler`) | `GET /accounts` | Accounts as `{ id, email, roles }`, ordered by e-mail address: every account for an Admin, only those with the role Medlem for a Træner (`MembersOnly`). Needs a token with the role Træner or Admin (`TraenerOrAdmin`, #894: staff choose a member in the portal's notification log): 401 without a token, 403 for a Medlem. Never the password or the hash. Identity checks tokens closed by default (`AddFitLifeJwtAuthentication()`, `AddFitLifeAuthorization()`); `POST /accounts`, `POST /tokens`, `POST /password-reset`, `POST /password-reset/confirm`, `/health` and, in Development, the OpenAPI document and Scalar are marked open |
| Command | `GiveRoleCommand` (`ChangeRoleHandler`) | `PUT /accounts/{id}/roles/traener` | An Admin gives the account the role Træner (#365): `Account.GiveRole`, then `IAccountRepository.SaveRolesAsync` only when the roles changed. 204, also when it had the role; 404 for an unknown id; 401 without a token, 403 without Admin. One Information line per change with both account ids and the change, never an e-mail address. The token carries the roles from log-in, so the change applies from the next log-in (ADR 009) |
| Command | `TakeRoleCommand` (`ChangeRoleHandler`) | `DELETE /accounts/{id}/roles/traener` | An Admin takes the role Træner (#365): `Account.TakeRole`. 204, also when it never had the role; 409 when Træner is its only role, since an account always keeps one (`RoleChange.LastRoleKept`) |
| Command | `ChangePasswordCommand` (`ChangePasswordHandler`) | `PUT /accounts/me/password` | A logged-in person changes their own password (#1195): the account is the token's `sub`, never the body or the path, and any role may. Checks `currentPassword` against the stored hash, then `Account.SetPasswordHash` with the new one's hash and `IAccountRepository.SavePasswordHashAsync`, which a reset (#1097) can share. 204 when changed; 400 when `newPassword` breaks the rule of `POST /accounts` (at least 8 characters); 409 `WrongPassword` when the current password is wrong, not 401, which the portal reads as logged out. One line per change and per wrong password, with the account id only. The gateway limits it per client address in log-in's zone. A token issued before the change stays valid until it expires (60 minutes, `TokenWriter.Lifetime`), as for role changes (ADR 009); revoking tokens is out of scope |
| Command | `CreatePasswordResetLinkCommand` (`CreatePasswordResetLinkHandler`) | `POST /password-reset` | "Glemt adgangskode" (#1097): when an account has the e-mail address, stores a new Nulstillingslink and mails it with `IPasswordResetMailSender` (`SmtpPasswordResetMailSender`, over SMTP: ADR 012). Always 202, also for an unknown address or a failed mail (logged as a warning), so nobody can find out who has an account. The controller only adds the request to `PendingPasswordResets` (in memory, at most 1000 waiting; one more is dropped with a warning) and answers; `PasswordResetBackgroundService` runs the handler after the answer, one request at a time, so the answer time doesn't show it either. Open, with no token; the gateway limits it and `POST /password-reset/confirm` per client address in log-in's zone. Logs the account id only, never the address or the token |
| Command | `ResetPasswordCommand` (`ResetPasswordHandler`) | `POST /password-reset/confirm` | Sets a new password with a Nulstillingslink's token (#1097): `Account.SetPasswordHash` and `IAccountRepository.SavePasswordHashAsync`, as `PUT /accounts/me/password` does, and marks the link used. 204 when set; 400 with a `code`: `UnknownLink`, `LinkAlreadyUsed`, `LinkExpired`, or `PasswordTooShort` (the rule of `POST /accounts`, at least 8 characters). Open, with no token |
| Seed | `DemoAccountSeeder` (`DemoAccountSeedService`) | – | Only when `Seed:DemoAccounts` is `true`: after start-up, adds `medlem@`, `traener@` and `admin@fitlife.example`, each with its one role and a password from `Seed:MedlemPassword`, `Seed:TraenerPassword` or `Seed:AdminPassword`. An account that exists is left as it is. `/health` is unhealthy until the seed has finished; a failed seed is logged as an error and the service keeps running |

Identity publishes no events: Membership reads the account's id from the token.

## Talks to

| Other context / system | How | Pattern | Why |
|---|---|---|---|
| Every service | The JWT it issues, checked by `libs/FitLife.Authentication` (#183) | Open Host Service (JWT) | Each service checks the same token in the same way (CONTEXT-MAP section 4) |
| A mail server (Mailpit in compose, Gmail SMTP in production) | SMTP with MailKit (`Mail/SmtpPasswordResetMailSender.cs`, `Smtp:*` settings, #1097) | Behind the port `IPasswordResetMailSender` | Mails the Nulstillingslink to the person ([ADR 012](../../docs/adr/012-mail-provider.md)) |

## Rules for this folder

1. Change state only through methods on the aggregate root. Types in `*.Domain` have no public setters.
2. Business rules live in the domain model, not in controllers or application services.
3. Reference other aggregates and other contexts by Id only. Never hold their objects.
4. One repository for each aggregate root (`I<Root>Repository`). No repository for a child.
5. Don't reference code under another `src/<Service>/`. Use its API or its events. The build fails anyway.
6. Use only names from `GLOSSARY.md`. Need a new term? Add the row in the same PR. Never invent a synonym.
7. Every invariant has a unit test, written first. It must fail if the rule is removed.
8. A password is stored only as a hash, and never logged (TEAM003).
