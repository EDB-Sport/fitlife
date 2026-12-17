# FitLife Digital

Et bookingsystem til et fitnesscenter, bygget som eksamensprojekt: .NET 10 microservices, en Blazor medlemsportal, MongoDB, RabbitMQ og en Nginx gateway, alt sammen kørende i Docker.

**Live site:** https://edb-fitlife.switzerlandnorth.azurecontainer.io

> Dette er et demosystem. Alle konti og adgangskoder nedenfor er opdigtede testdata.

## Demo-logins

| Rolle | E-mail | Adgangskode |
|---|---|---|
| Medlem | `medlem@fitlife.example` | `change-me-demo-medlem` |
| Træner | `traener@fitlife.example` | `change-me-demo-traener` |
| Admin | `admin@fitlife.example` | `change-me-demo-admin` |

De virker både på live site og lokalt. Du kan også oprette dit eget medlem på **/bliv-medlem** (en vilkårlig e-mail, adgangskode på mindst 8 tegn).

## Kør det lokalt

Du skal kun bruge **Docker** (Docker Desktop på Windows/Mac).

```bash
git clone https://github.com/EDB-Sport/fitlife.git
cd fitlife/deploy/compose
cp .env.example .env
docker compose up -d --wait --build
```

Første build tager et par minutter. Når det er færdigt, så åbn **http://localhost:8080**.

Hvis første kørsel slutter med `container ... is unhealthy`, så kør bare `docker compose up -d --wait` igen: ved et koldt første build kan Vault starte for langsomt til services.

- Den lokale forside er en statusside, der viser hver service og har demo-logins med ét klik.
- Grafana (logs): http://localhost:8080/grafana/ med bruger `fitlife-admin`, adgangskode `change-me-grafana`
- Stop: `docker compose down` (tilføj `-v` for også at slette data)

For at bygge .NET-koden uden Docker skal du have .NET 10 SDK: kør `dotnet build` og `dotnet test` fra roden af repo'et.

## Prøv det i portalen

1. Åbn `/hold` for at se holdplanen.
2. Log ind som Medlem, eller opret dig på `/bliv-medlem`, og tryk **Tilmeld** for at booke et hold. Dine bookinger står på `/mine-hold`.
3. Administrer dit medlemskab på `/mit-medlemskab` (pause, opsig, fortryd).
4. Log ind som Træner og åbn `/personale/hold` for at planlægge, flytte eller aflyse hold.
5. Log ind som Admin og åbn `/admin/konti` for at give eller fjerne rollen Træner.

## Test API'et med Postman

Alle API-kald går gennem gateway: `http://localhost:8080` lokalt, eller live site-URL'en.

### Mulighed A: kør de færdige collections

1. Klik **Import** i Postman og vælg filerne i `tests/postman/`:
   - en collection, f.eks. `e2e/booking-flow.postman_collection.json`
   - environments `environments/local.postman_environment.json` (din lokale stack) og `environments/azure.postman_environment.json` (live site)
2. Vælg **FitLife local** eller **FitLife azure** i environment-dropdown'en øverst til højre.
3. Højreklik på collection og vælg **Run collection**. Hver request har tests, der viser grønt eller rødt.

Gode collections at starte med:

| Collection | Hvad den gør |
|---|---|
| `e2e/booking-flow` | logger ind, læser holdplanen, booker et hold, ser det og afmelder det |
| `e2e/waitlist-flow` | et fuldt hold, en venteliste, og pladsen der går videre til næste medlem |
| `e2e/log-in-and-roles` | opretter en konto, logger ind, Admin giver og fjerner rollen Træner |
| `services/*` | én collection pr. service, med happy paths og fejltilfælde |

Fra kommandolinjen i stedet (kræver Node.js):

```bash
npx newman run tests/postman/e2e/booking-flow.postman_collection.json -e tests/postman/environments/local.postman_environment.json
```

Gateway tillader kun 10 logins i minuttet, og `services/*` collections logger ind mange gange. Får du `429 Too Many Requests`, så vent et minut og kør igen. Lokalt kan du hæve grænsen: sæt `LOGIN_RATE_BURST=100` i `deploy/compose/.env` og kør `docker compose up -d --wait`.

### Mulighed B: kald endpoints manuelt

1. **Log ind** for at få et token:

   `POST http://localhost:8080/api/identity/tokens` med en raw JSON body:
   ```json
   { "email": "medlem@fitlife.example", "password": "change-me-demo-medlem" }
   ```
   Kopiér `accessToken` fra response.

2. **Brug token:** på de næste requests skal du åbne fanen **Authorization**, vælge **Bearer Token** og indsætte det.

3. **Prøv disse:**

| Method | URL | Auth |
|---|---|---|
| `GET` | `/api/booking/class-sessions` | ingen |
| `POST` | `/api/membership/members` | Bearer (giver den indloggede konto et medlemskab) |
| `POST` | `/api/booking/class-sessions/{id}/reservations` | Bearer (book en plads; tag `id` fra holdplanen) |
| `GET` | `/api/booking/reservations/mine` | Bearer |
| `DELETE` | `/api/booking/class-sessions/{id}/reservations/mine` | Bearer (afmeld) |
| `GET` | `/api/membership/members/me` | Bearer |
| `POST` | `/api/identity/accounts` | ingen (opret konto: `{ "email": "...", "password": "..." }`) |
| `GET` | `/api/identity/accounts` | Bearer, kun Admin |

Uden token, eller med den forkerte rolle, får du `401` eller `403`.

## Projektstruktur

| Mappe | Indhold |
|---|---|
| `src/` | services: Booking, Membership, Identity, Notification, Training, MCP-serveren og Blazor-medlemsportalen |
| `tests/` | unit- og integrationstests (xUnit) og Postman collections |
| `deploy/compose/` | den lokale Docker stack |
| `deploy/azure/` | Azure deployment (Bicep) |
| `docs/` | arkitektur, ADR'er, domænemodel og metode |
