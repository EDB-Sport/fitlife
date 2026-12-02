# Access: who may call which endpoint or open which page

The one table of which role may call which endpoint or open which page. [ADR 009](../adr/009-log-in-and-roles.md) records how log-in and roles work. A PR that adds or changes an endpoint or a page updates its row (`docs/PR_RULES.md`).

This table is a reference, not a second spec. When an issue and the table disagree, the issue wins and the table is fixed.

**How to read it**
- **Open** `yes`: no token is needed, so every role may call it and the three role cells say `yes`. `–` in Open: a valid token is needed.
- A role cell is `yes` (the role may) or `–` (the role may not).
- A row marked **(planned)** is not on `develop` yet. Its cells are what its issue says.
- A row without "(planned)" shows the code on `develop`. Where the Issue column also names an open issue that changes it, the cells show the code today and the issue says what changes.
- Paths are the service's own. The gateway adds `/api/<service>/` in front (for example `/api/booking/class-sessions`). Roles are the glossary's values: Medlem, Træner, Admin (`FitLifeRoles`).
- Staff is Træner or Admin: Admin may do everything Træner may, so a staff action has `yes` for both, and a new one uses `TraenerOrAdmin`, never Træner alone ([ADR 009](../adr/009-log-in-and-roles.md)).
- Roles add up: one account may hold Medlem and Træner at once, and may do what either role may ([ADR 009](../adr/009-log-in-and-roles.md) on the roles; [#710](https://github.com/EDB-Sport/fitlife/issues/710)).

| Endpoint or page | Service | Open | Medlem | Træner | Admin | Issue |
|---|---|---|---|---|---|---|
| `POST /accounts` | IdentityService | yes | yes | yes | yes | [#234](https://github.com/EDB-Sport/fitlife/issues/234) |
| `POST /tokens` | IdentityService | yes | yes | yes | yes | [#235](https://github.com/EDB-Sport/fitlife/issues/235) |
| `GET /accounts` | IdentityService | – | – | yes | yes | [#364](https://github.com/EDB-Sport/fitlife/issues/364); Træner too in [#894](https://github.com/EDB-Sport/fitlife/issues/894), who gets only the accounts with the role Medlem: staff choose a member by e-mail address in the notification log |
| `PUT /accounts/{id}/roles/traener` | IdentityService | – | – | – | yes | [#365](https://github.com/EDB-Sport/fitlife/issues/365) |
| `DELETE /accounts/{id}/roles/traener` | IdentityService | – | – | – | yes | [#365](https://github.com/EDB-Sport/fitlife/issues/365) |
| `GET /class-sessions` | BookingService | yes | yes | yes | yes | [#254](https://github.com/EDB-Sport/fitlife/issues/254), stays open in [#369](https://github.com/EDB-Sport/fitlife/issues/369); filters `centerId` and `classTypeId` ([#1030](https://github.com/EDB-Sport/fitlife/issues/1030)) |
| `GET /class-sessions/{id}/participants` | BookingService | – | – | yes | yes | [#1024](https://github.com/EDB-Sport/fitlife/issues/1024): the member ids with a reservation, and the waitlist with positions |
| `GET /class-sessions/mine` | BookingService | – | – | yes | yes | [#1143](https://github.com/EDB-Sport/fitlife/issues/1143): the upcoming class sessions the account leads, with the member ids on them |
| `POST /class-sessions/{id}/reservations` | BookingService | – | yes | – | – | [#260](https://github.com/EDB-Sport/fitlife/issues/260), Medlem only in [#369](https://github.com/EDB-Sport/fitlife/issues/369) |
| `POST /class-sessions/{id}/waitlist` | BookingService | – | yes | – | – | [#263](https://github.com/EDB-Sport/fitlife/issues/263), Medlem only in [#369](https://github.com/EDB-Sport/fitlife/issues/369) |
| `DELETE /class-sessions/{id}/reservations/mine` | BookingService | – | yes | – | – | [#262](https://github.com/EDB-Sport/fitlife/issues/262) |
| `DELETE /class-sessions/{id}/waitlist/mine` | BookingService | – | yes | – | – | [#264](https://github.com/EDB-Sport/fitlife/issues/264) |
| `GET /reservations/mine` | BookingService | – | yes | – | – | [#265](https://github.com/EDB-Sport/fitlife/issues/265) |
| `POST /class-sessions` | BookingService | – | – | yes | yes | [#238](https://github.com/EDB-Sport/fitlife/issues/238); a Træner leads it themselves, an Admin chooses a Træner or none ([#1143](https://github.com/EDB-Sport/fitlife/issues/1143)) |
| `POST /class-sessions/{id}/cancellation` | BookingService | – | – | yes | yes | [#239](https://github.com/EDB-Sport/fitlife/issues/239); a Træner only their own or one with no account ([#1143](https://github.com/EDB-Sport/fitlife/issues/1143)) |
| `PUT /class-sessions/{id}/start` | BookingService | – | – | yes | yes | [#241](https://github.com/EDB-Sport/fitlife/issues/241); a Træner only their own or one with no account ([#1143](https://github.com/EDB-Sport/fitlife/issues/1143)) |
| `PUT /class-sessions/{id}/capacity` | BookingService | – | – | yes | yes | [#1029](https://github.com/EDB-Sport/fitlife/issues/1029); a Træner only their own or one with no account ([#1143](https://github.com/EDB-Sport/fitlife/issues/1143)) |
| `POST /members` | MembershipService | – | yes | yes | yes | [#170](https://github.com/EDB-Sport/fitlife/issues/170), any role in [#368](https://github.com/EDB-Sport/fitlife/issues/368). The body may hold the person's name ([#1024](https://github.com/EDB-Sport/fitlife/issues/1024)) |
| `GET /members/me` | MembershipService | – | yes | yes | yes | [#247](https://github.com/EDB-Sport/fitlife/issues/247), any role in [#368](https://github.com/EDB-Sport/fitlife/issues/368) |
| `GET /members/by-account/{accountId}` | MembershipService | – | yes | yes | yes | [#170](https://github.com/EDB-Sport/fitlife/issues/170), any role in [#368](https://github.com/EDB-Sport/fitlife/issues/368). A Medlem gets only their own account (another answers 404); Træner and Admin get any account ([#894](https://github.com/EDB-Sport/fitlife/issues/894)) |
| `GET /members/names` | MembershipService | – | – | yes | yes | [#1024](https://github.com/EDB-Sport/fitlife/issues/1024): the names of the members whose ids are asked for |
| `PUT /members/me/pause` | MembershipService | – | yes | yes | yes | [#248](https://github.com/EDB-Sport/fitlife/issues/248), any role in [#368](https://github.com/EDB-Sport/fitlife/issues/368) |
| `DELETE /members/me/pause` | MembershipService | – | yes | yes | yes | [#248](https://github.com/EDB-Sport/fitlife/issues/248), any role in [#368](https://github.com/EDB-Sport/fitlife/issues/368) |
| `POST /members/me/cancellation` | MembershipService | – | yes | yes | yes | [#249](https://github.com/EDB-Sport/fitlife/issues/249), any role in [#368](https://github.com/EDB-Sport/fitlife/issues/368) |
| `POST /members/me/payment` | MembershipService | – | yes | yes | yes | [#250](https://github.com/EDB-Sport/fitlife/issues/250), [#267](https://github.com/EDB-Sport/fitlife/issues/267) |
| `GET /notifications?memberId={id}` | NotificationService | – | – | yes | yes | [#221](https://github.com/EDB-Sport/fitlife/issues/221) |
| `/mcp`, the tool `list_class_sessions` | McpServer | yes | yes | yes | yes | [#214](https://github.com/EDB-Sport/fitlife/issues/214) |
| `/mcp`, the five member tools | McpServer | – | yes | – | – | [#215](https://github.com/EDB-Sport/fitlife/issues/215), Medlem only ([#710](https://github.com/EDB-Sport/fitlife/issues/710)); a scope per tool in [#977](https://github.com/EDB-Sport/fitlife/issues/977): `list_my_reservations` needs `reservations:read`, and `reserve_seat`, `cancel_reservation`, `join_waitlist` and `leave_waitlist` need `reservations:write`. Only a Medlem's token has them, so a staff-only account gets a tool error that names the missing scope, and nothing is sent to Booking. The server passes the token to Booking ([#260](https://github.com/EDB-Sport/fitlife/issues/260) to [#265](https://github.com/EDB-Sport/fitlife/issues/265)), which checks the signature and the role |
| `/` (Home) | MemberPortal.Web | yes | yes | yes | yes | [#8](https://github.com/EDB-Sport/fitlife/issues/8), the member's dashboard for a log-in in [#735](https://github.com/EDB-Sport/fitlife/issues/735), the status page in the local stack in [#713](https://github.com/EDB-Sport/fitlife/issues/713), up or down per service in [#714](https://github.com/EDB-Sport/fitlife/issues/714), RabbitMQ's queues in [#715](https://github.com/EDB-Sport/fitlife/issues/715), how to run it and the links in [#717](https://github.com/EDB-Sport/fitlife/issues/717) |
| `/Error` | MemberPortal.Web | yes | yes | yes | yes | [#8](https://github.com/EDB-Sport/fitlife/issues/8) |
| `/status` (DevTools only) | MemberPortal.Web | yes | yes | yes | yes | [#713](https://github.com/EDB-Sport/fitlife/issues/713), feature progress in [#723](https://github.com/EDB-Sport/fitlife/issues/723), log-in as a demo account in [#718](https://github.com/EDB-Sport/fitlife/issues/718), the Booking flow buttons as the demo Medlem in [#719](https://github.com/EDB-Sport/fitlife/issues/719), the Membership flow buttons as any demo account in [#720](https://github.com/EDB-Sport/fitlife/issues/720), the demo Medlem's delivery log, read as the demo Træner, in [#722](https://github.com/EDB-Sport/fitlife/issues/722), the smoke collection's command and report link in [#724](https://github.com/EDB-Sport/fitlife/issues/724) |
| `/status/newman-rapport` (DevTools only) | MemberPortal.Web | yes | yes | yes | yes | [#724](https://github.com/EDB-Sport/fitlife/issues/724): the smoke collection's HTML report that `docker compose run --rm newman` writes; 404 before the first run |
| `/hold` | MemberPortal.Web | yes | yes | yes | yes | [#205](https://github.com/EDB-Sport/fitlife/issues/205) |
| `/log-ind` | MemberPortal.Web | yes | yes | yes | yes | [#206](https://github.com/EDB-Sport/fitlife/issues/206) |
| `/log-ud` | MemberPortal.Web | yes | yes | yes | yes | [#206](https://github.com/EDB-Sport/fitlife/issues/206) |
| `/bliv-medlem` | MemberPortal.Web | yes | yes | yes | yes | [#209](https://github.com/EDB-Sport/fitlife/issues/209) |
| `/mine-bookinger` | MemberPortal.Web | – | yes | – | – | [#208](https://github.com/EDB-Sport/fitlife/issues/208), Medlem only ([#710](https://github.com/EDB-Sport/fitlife/issues/710)): the page checks only a log-in and Booking needs Medlem ([#369](https://github.com/EDB-Sport/fitlife/issues/369)), so a staff-only account sees "Du skal være medlem for at se dine bookinger." |
| `/overblik` | MemberPortal.Web | – | yes | yes | yes | [#735](https://github.com/EDB-Sport/fitlife/issues/735): the dashboard that `/` shows a logged-in person, on its own route for the local stack, where the status page owns `/`. A staff-only account sees "Du skal være medlem." (Booking answers 403) |
| `/mit-medlemskab` | MemberPortal.Web | – | yes | yes | yes | [#624](https://github.com/EDB-Sport/fitlife/issues/624) (status), [#210](https://github.com/EDB-Sport/fitlife/issues/210), [#211](https://github.com/EDB-Sport/fitlife/issues/211), [#535](https://github.com/EDB-Sport/fitlife/issues/535) |
| `/personale/hold` | MemberPortal.Web | – | – | yes | yes | [#739](https://github.com/EDB-Sport/fitlife/issues/739): schedules, moves and cancels a class session with the three staff endpoints above; opens who is on it ([#1024](https://github.com/EDB-Sport/fitlife/issues/1024)); a Træner sees the buttons only on their own class sessions and those without an account ([#1143](https://github.com/EDB-Sport/fitlife/issues/1143)); the nav link only for Træner and Admin ([#774](https://github.com/EDB-Sport/fitlife/issues/774)) |
| `/personale/mine-tider` | MemberPortal.Web | – | – | yes | yes | [#1143](https://github.com/EDB-Sport/fitlife/issues/1143): the upcoming class sessions the account leads, and who is on each |
| `/personale/beskeder` | MemberPortal.Web | – | – | yes | yes | [#740](https://github.com/EDB-Sport/fitlife/issues/740); staff choose the member from the accounts with the role Medlem, by e-mail address, and the portal maps the account to the member id ([#894](https://github.com/EDB-Sport/fitlife/issues/894)) |
| `/ingen-adgang` | MemberPortal.Web | yes | yes | yes | yes | [#896](https://github.com/EDB-Sport/fitlife/issues/896): where the cookie sends a logged-in person without the page's role: the layout, "Ingen adgang" and one sentence with a link to `/overblik` |
| `/admin/konti` | MemberPortal.Web | – | – | – | yes | [#741](https://github.com/EDB-Sport/fitlife/issues/741): `FitLifePolicies.Admin`; a Træner or a Medlem is sent to `/ingen-adgang` |
| `GET /health` | every service, the portal and the gateway | yes | yes | yes | yes | – |
| `GET /health/live` | NotificationService, BookingService | yes | yes | yes | yes | [#303](https://github.com/EDB-Sport/fitlife/issues/303) |
| The OpenAPI document and Scalar, in Development only | BookingService, IdentityService, MembershipService, NotificationService | yes | yes | yes | yes | – |
