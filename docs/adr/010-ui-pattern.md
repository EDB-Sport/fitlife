# ADR 010: The UI pattern, one member portal through the gateway

- **Status:** proposed
- **Date:** 2026-12-02
- **Deciders:** Jesper (proposal). Accepted only after the group answers on issue #978.

## Context

TO-BE-kontekst §10 (Must, Frontend) says "Valg af UI-mønster begrundes", and §11 still lists it as open: "monolitisk frontend, micro frontends eller BFF". The report has to point at a reason. ADR 003 decides the Blazor render mode and the component library, not how the user interface is cut, and no other ADR does.

The repo has already chosen in practice. This ADR records what is built, with the file that shows each fact, and why we keep it.

- **One portal for everyone.** `src/MemberPortal.Web` is one Blazor Web App with one container. It serves the front page, log-in, the member's pages (`Components/Pages/Dashboard`, `Booking`, `Membership`, `Notifications`, `Training`, `Account`), the staff pages under `/personale/` (`Components/Pages/Staff`) and the Admin page `/admin/konti` (`Components/Pages/Admin`). The trainer portal that TO-BE-kontekst §6 names as a channel is therefore a section of this app, not a second app.
- **Roles decide who sees a page, not a separate app.** A staff page has `[Authorize(Policy = FitLifePolicies.TraenerOrAdmin)]` and the Admin page `FitLifePolicies.Admin` (`StaffClassSessions.razor.cs`, `NotificationLog.razor.cs`, `Accounts.razor.cs`). The same roles are checked again in each service (ADR 009), so the portal's check is a convenience, not the protection (PS1).
- **Every API call to a service goes through the Nginx gateway.** Typed `HttpClient`s per service in `Clients/` (`Identity`, `Membership`, `Booking`, `Notification`, `Training`), registered in `ClientRegistration.cs` with the gateway's address from `Gateway:BaseUrl`. The gateway routes `/api/<context>/` to the service, `/mcp` to the MCP server and `/grafana/` to Grafana, answers `/health` itself, and sends everything else to the portal (`deploy/compose/nginx/default.conf.template`). The one exception is the dev-only status page, which reads each service's `/health` and RabbitMQ's queues directly over the compose network and not through the gateway (`src/MemberPortal.Web/DevTools/ServiceStatusReader.cs`, `deploy/compose/services.yml`); it is off in Azure (`DevTools:Enabled`). The portal has no `ProjectReference` to a service; its own records follow the committed OpenAPI contracts (`docs/TECHNICAL_REFERENCE.md` section 6a).
- **The portal has no data and no API of its own.** Among others, `Program.cs` maps the Razor pages, the health checks, log-out, a redirect from the old `/mine-bookinger` to `/mine-hold`, the member's download of their training data, static assets and, only when `DevTools:Enabled` is on, the Newman report (an HTML file); apart from `/health`, which answers the portal's status as JSON (`libs/FitLife.Health/HealthCheckResponse.cs`), its only JSON endpoint is that download (`/mine-pt-forloeb/eksport`), which passes Training's export on as a file (`Components/Pages/Training/MyTrainingDataExport.cs`), and no page fetches JSON. The business rules stay in the services (PA3).
- **A page that needs two services calls both.** `MemberDashboard` reads Membership and Booking, and a failed read shows its own sentence while the other part still shows (`Components/Pages/Dashboard/MemberDashboard.razor.cs`).
- **Rendering.** Static server-side rendering is the default (ADR 003). `Program.cs` registers Interactive Server (`AddInteractiveServerComponents`, `AddInteractiveServerRenderMode`), but no component asks for it today (no `@rendermode` in `Components/`). Static pages are rendered on the server too, so they call the services the same way.

### Does the portal already play a BFF role?

A BFF (backend for frontend) is an aggregating gateway made for one specific user interface, with one per client type such as web, Android or iOS (IT-arkitektur M14, *UI Arkitekturmønstre*; Newman, *Building Microservices*, 2nd ed., ch. 14, "one experience, one BFF", p. 483). Newman calls a BFF "the obvious place" for a web UI that is generated on the server with templating (p. 486), and says that for an application with only a web UI it pays only when a significant amount of aggregation is needed on the server side (p. 487). Measured against that, the portal is **a BFF in its role, but not in its shape**.

What is the same:
- Server-side code sits between the browser and the services and calls them on the browser user's behalf. No page script calls a service: the browser gets HTML from the portal.
- The portal holds the token. It is in the authentication cookie (HttpOnly, encrypted by Data Protection; ADR 003), and `BearerTokenHandler` adds it to each call to a service. Browser script never sees it.
- The portal shapes the services' answers for one interface: it combines two services on the dashboard, turns each rejection `code` into a Danish sentence (`ErrorSentences.cs`) and decides what a page shows when one service is down.

What is not the same:
- **It has no aggregation endpoints.** A BFF exposes its own API that returns what one screen needs, and the client calls that. The portal exposes pages. The "BFF" and the front end are one deployable, because Blazor renders on the server. With WebAssembly (rejected in ADR 003) there would have been a browser app and a server behind it, and then a BFF would have been a separate piece.
- **It serves one client type.** One portal serves every web user: members, staff and Admin, on one layout. A BFF per channel would give one backend for the member web, one for staff and one for a mobile app.
- **It does not serve the other channels.** The MCP server (ADR 008) is a second channel. It reaches Booking through the same gateway route `/api/booking` with the caller's own token, and does not pass through the portal (`src/McpServer/Booking/BookingClient.cs`). So the portal's page code cannot be the home of a rule, or the assistant would not get it (PA3). The rule stays in the service.

## Decision

The PoC keeps **one monolithic frontend**: one Blazor portal for members and staff, which calls each service's API through the gateway with typed clients, and has no aggregating backend of its own. It plays the BFF's role for the web channel (token, shaping, per-page error handling) without being a separate BFF.

We chose this because the course's own rule of thumb for the case fits us: "Kun ét lille team og ét produkt: Monolithic frontend kan være ok. Lav kompleksitet kan slå arkitekturidealisme" (M14, *UI Arkitekturmønstre*). The key question there is "Hvilket team skal kunne ændre dette uden at vente på andre?" Today the answer is one group, one product and 21 pages (23 routes, with the error page and the dev-only status page), so a split would add deployables and no independence.

## Alternatives considered

- **Micro frontends, one per bounded context** (page-based, or widget-based inside a container app). The course describes page-based decomposition as good for team-aligned teams and as needing strong integration rules, and the widget-based kind as needing a container application and events between components (M14, *UI Arkitekturmønstre*). Newman calls the pattern essential for stream-aligned teams that own both a service and its UI, and less fitting when a capability does not sit neatly in one page or widget (ch. 14, pp. 464-465). Not chosen in the PoC:
  - The gain is that the team owning a context can change its pages without waiting for others (Newman ch. 14, p. 465, stream-aligned teams). We have one group and one reviewed flow into `develop` (ADR 006), so no team waits for another.
  - Five contexts (Identity, Membership, Booking, Notification and Training) would mean five sets of pages, each needing the log-in cookie, the layout and the shared components in `Components/Shared/`, either copied or shared as a library.
  - A page such as the dashboard shows Membership and Booking together. Page-based micro frontends cut exactly there, and the widget-based kind would add runtime complexity to solve it.
  - The course's own exercise (M14.01) puts Razor pages inside a service. We keep the services free of UI (ADR 003: every UI has its own container, services stay APIs).
- **A BFF per channel** (member web, staff web, a mobile app). The course lists it for a mobile app with its own data and latency needs (M14, *UI Arkitekturmønstre*) and warns about duplicated code; Newman says the same about duplication among BFFs and about merging them back into one gateway (ch. 14, pp. 483-484). Not chosen in the PoC:
  - There is only one client type. TO-BE-kontekst §6 names "medlemsapp/web" and a trainer portal, but §10 builds a web dashboard, and a native app is not in the PoC.
  - A separate staff backend would not make staff pages safer, because each service checks the role itself (ADR 009).
  - Each extra BFF is another container, cookie handling and set of typed clients to keep in step with the contracts.

## Consequences

- **Easier:** one container, one deployment and one set of typed clients to keep in step with the contracts. A new page uses the shared components and the cookie that are already there. The report can show one portal and one reason.
- **The token lives in the portal's cookie** (ADR 003). If Interactive Server is used on a page, its components have no `HttpContext`, so they copy the token into a scoped holder when the circuit starts. That is not built, because no page uses Interactive Server yet.
- **The MCP server is a second channel on the same APIs** (ADR 008, PA3). Anything a member does in the portal must also be possible through the services alone, so a rule belongs in a service and never in a page.
- **A page that needs data from two services calls both,** and must decide what to show when one fails. The dashboard does that by showing the part that worked. A page that needed three services in a row would be slow and would carry more of this code.
- **Harder:** the portal is one deployable for members and staff, so a change to a staff page releases the member pages too, and one failure in the portal takes both down. With 21 pages and one group we accept that.
- **Revisit this decision if:**
  - a second client type is built (a native member app or a separate trainer app), which is where a BFF per channel starts to pay;
  - separate teams come to own contexts with their own release rhythm, which is where micro frontends start to pay;
  - a page's calls to several services become slow or carry rules, so an aggregation endpoint would be cheaper than the page doing it;
  - the staff pages need a different security or scaling setup from the member pages.
- **Must do:** the portal's typed clients stay thin and the rules stay in the services. When this ADR is accepted, the PR that accepts it links the group's answer on #978.

## Sources

Read for this ADR: IT-arkitektur M14, *Brugergrænseflader i microservices* (slides *UI Arkitekturmønstre* and *UI Organisering og Ejerskab*, exercise M14.01), Newman, *Building Microservices*, 2nd ed., ch. 14 (pp. 464-465 and 480-487, in the course's Canvas), and TO-BE-kontekst §6, §10 and §11. Not read: Calçado, *The Back-end for Front-end Pattern*, and Fowler (Cam Jackson), *Micro Frontends*, which the module lists. What this ADR says about them comes through the slides and Newman's summary of them.
