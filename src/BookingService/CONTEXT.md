# Booking (`src/BookingService/`)

> From `docs/templates/CONTEXT.md`. Keep it under about 80 lines, and update it in the same PR that changes the model.
> **Status: invariants 1–8 modelled (#155–#162).** The context map (`docs/domain/CONTEXT-MAP.md`) is decided in ADR 007. The tactical model below follows METHODOLOGY section 11; the rules come from the TO-BE-kontekst §8 (Booking). Each further invariant is its own issue.

## Purpose

Class scheduling and booking, a core subdomain: one class schedule for all six centres, where members reserve a seat, cancel, or join a waitlist (context map).

## Language in this context

The rows are in `GLOSSARY.md`; this is the part Booking uses.

| Term | Meaning here | In code |
|---|---|---|
| Hold | One scheduled run of a class, with a capacity | `ClassSession` |
| Kapacitet | How many members can have a reservation on one class session | `Capacity` |
| Booking | A member's seat on one class session | `Reservation` |
| Ventelisteplads | A member's place in the queue for a full class session | `WaitlistEntry` |
| Medlem | Booking only knows the member's id | `MemberId` (a `Guid`) |
| Center | One of the six centres. A class session knows its id; the class schedule shows its name (reference data, read-only) | `CenterId` (a `Guid`), `Models/Center` |
| Holdtype | The kind of class a class session is a run of. A class session knows its id; the class schedule shows its name (reference data, read-only) | `ClassTypeId` (a `Guid`), `Models/ClassType` |
| Instruktør | The trainer who leads a class session. Booking only knows the name | `Instructor` |
| Holdoplysninger | A class session's centre, class type, instructor and duration | `ClassSessionDetails` |
| Booking oprettet | A member got a seat, directly or from the waitlist | `ReservationMade` |
| Booking afmeldt | A member gave up their seat | `ReservationCancelled` |
| Sen afmelding | A cancellation under 2 hours before start, statistics only. A seat from the waitlist is never late | `ReservationCancelled.IsLateCancellation` |
| Ventelisteplads udløbet | The waitlist closed and a member's waitlist entry was removed without a seat | `WaitlistEntryExpired` |
| Hold aflyst | A class session will not take place | `ClassSessionCancelled` |
| Hold ændret | A class session got a new start time. Its reservations and waitlist entries are kept | `ClassSessionChanged` |

## Aggregates

**`ClassSession`** (root), in `Domain/`. Reservations and waitlist entries change only through its methods, so the root can guard every rule below. No public setters (METHODOLOGY §11.2 rule 4).

| Part | Kind | Notes |
|---|---|---|
| `ClassSession` | Aggregate root | Id, `Capacity`, start time, `ClassSessionDetails` (centre id, class type id, instructor, duration), whether it is cancelled, the reservations, the waitlist |
| `Reservation` | Entity, inside the aggregate | Its own `Id`, which `ReservationMade` carries (#192). Made by `ClassSession.Reserve`, or from the waitlist (`IsFromWaitlist`). `IsFromBeforeAChangedStart` marks a seat reserved before `ChangeStart`; it is stored with the reservation (#241) |
| `Capacity` | Value object | At least 1 seat |
| `ClassSessionDetails` | Value object | Centre id, class type id, `Instructor` and a duration of more than zero. No start time: that is `ClassSession.StartTime` |
| `Instructor` | Value object | A name that isn't empty or white space |
| `WaitlistEntry` | Entity, inside the aggregate | Made only by `ClassSession.JoinWaitlist`; becomes a `Reservation` when a seat is freed |

**What happens on concurrent changes:** optimistic concurrency on a version number (`ClassSession.Version`): a save goes through only when nobody saved since the class session was read, else it throws `Application/ConcurrencyConflictException`. Reserving reads again and retries once; after that, and on every other endpoint, the answer is 409 with `code: ConcurrentChange` (`Api/ConcurrentChangeExceptionHandler`). No transactions or locks (#245).

### Invariants

| # | Rule (TO-BE §8) | Test or issue |
|---|---|---|
| 1 | The reservations never exceed the capacity | `ClassSessionTests.Reserve_WhenClassSessionIsFull_IsRejected` |
| 2 | A member can't reserve the same class session twice, and has at most one place on it: a seat or a waitlist entry | `ClassSessionTests.Reserve_WhenTheMemberAlreadyHasAReservation_IsRejected`, `ClassSessionTests.JoinWaitlist_WhenTheMemberAlreadyHasAReservation_IsRejected`, `ClassSessionTests.JoinWaitlist_WhenTheMemberIsAlreadyOnTheWaitlist_IsRejected` |
| 3 | A full class session offers a waitlist entry, first come first served | `ClassSessionTests.JoinWaitlist_WhenClassSessionIsFull_AddsWaitlistEntriesInTheOrderTheyWereMade`, `ClassSessionTests.JoinWaitlist_WithFreeSeats_IsRejected` |
| 4 | A freed seat goes to the first waitlist entry | `ClassSessionTests.CancelReservation_OnAFullClassSession_GivesTheSeatToTheFirstWaitlistEntry`, `ClassSessionTests.CancelReservation_WithAnEmptyWaitlist_FreesTheSeat` |
| 5 | Class sessions can be reserved at most 4 weeks ahead | `ClassSessionTests.Reserve_MoreThanFourWeeksAhead_IsRejected`, `ClassSessionTests.Reserve_ExactlyFourWeeksAhead_IsReserved` |
| 6 | The waitlist closes 2 hours before start: from exactly 2 hours `JoinWaitlist` refuses and `CloseWaitlist` closes (#314). A seat freed from then on is not handed on: it stays free, and the waitlist expires as `CloseWaitlist` expires it, also when the job hasn't run (#610) | `ClassSessionHandoverTests.CancelReservation_AfterTheWaitlistHasClosed_FreesTheSeatAndExpiresTheWaitlist`, `ClassSessionHandoverTests.CancelReservation_JustBeforeTheWaitlistCloses_GivesTheSeatToTheFirstWaitlistEntry`, `ClassSessionTests.JoinWaitlist_LessThanTwoHoursBeforeStart_IsRejected`, `ClassSessionTests.JoinWaitlist_ExactlyTwoHoursBeforeStart_IsRejected`, `ClassSessionWaitlistOpenTests.JoinWaitlist_JustMoreThanTwoHoursBeforeStart_IsJoined`, `WaitlistClosingJobTests`, `ClassSessionTests.CloseWaitlist_TwoHoursBeforeStart_RemovesTheWaitlistEntriesAndTellsEachMember`, `ClassSessionTests.CloseWaitlist_MoreThanTwoHoursBeforeStart_IsRejected` |
| 7 | A cancellation under 2 hours before start is a late cancellation | `ClassSessionTests.CancelReservation_LessThanTwoHoursBeforeStart_IsALateCancellation`, `ClassSessionTests.CancelReservation_OfASeatFromTheWaitlist_IsNeverALateCancellation` |
| 8 | A cancelled class session cancels every reservation and waitlist entry | `ClassSessionCancelTests.Cancel_RemovesEveryReservationAndWaitlistEntryAndNamesTheirMembers`, `ClassSessionCancelTests.Reserve_OnACancelledClassSession_IsRejected`, `ClassSessionCancelTests.Cancel_OnACancelledClassSession_RaisesNoSecondClassSessionCancelled`, `ClassSessionCancelTests.JoinWaitlist_OnACancelledClassSession_IsRejected` |
| 9 | After a changed start, a member who already had a reservation cancels free: never a late cancellation | `ClassSessionChangeStartTests.ChangeStart_ThenAMemberWhoHadAReservationCancelsUnderTwoHoursBeforeStart_IsNotALateCancellation`, `ClassSessionChangeStartTests.ChangeStart_ThenAMemberWhoReservedAfterwardsCancelsUnderTwoHoursBeforeStart_IsALateCancellation` |
| 10 | A class session that has started can't be reserved; a free seat can be taken until the start time (#312's safe default) | `ClassSessionStartedTests.Reserve_AfterTheClassSessionHasStarted_IsRejected`, `ClassSessionStartedTests.Reserve_JustBeforeStart_IsReserved` |
| 11 | A class session that has started can't be cancelled or moved: from the start on, `Cancel` and `ChangeStart` change nothing and raise nothing (#538, #312's safe default) | `ClassSessionCancelTests.Cancel_AfterTheClassSessionHasStarted_IsRejectedAndKeepsTheReservations`, `ClassSessionCancelTests.Cancel_JustBeforeTheStart_Cancels`, `ClassSessionChangeStartTests.ChangeStart_AfterTheClassSessionHasStarted_IsRejected`, `ClassSessionChangeStartTests.ChangeStart_JustBeforeTheStart_Changes` |

## Commands, queries and events

| Kind | Name | Notes |
|---|---|---|
| Command | `ClassSession.Reserve(memberId, clock)` | Returns `ReservationResult.Made`, `ClassSessionCancelled`, `MemberAlreadyHasReservation`, `ClassSessionStarted`, `TooFarAhead` or `ClassSessionFull`. The clock is a `TimeProvider` |
| Command | `Application/ReserveSeatCommand` | `POST /class-sessions/{id}/reservations` (#260). The handler asks Membership (`IMembershipClient`) for the member behind the token's account id, then calls `ClassSession.Reserve` with the `MemberId` and saves only on `Made`. Not a member, not active, or a class session that starts inside the member's pause period (`MemberLookup.IsPausedOn`: both days included, the UTC date of `StartTime`, also before the pause has started, #537): 403 `MembershipNotActive`; Membership unavailable: 503 `MembershipUnavailable` |
| Command | `Application/CancelReservationCommand` | `DELETE /class-sessions/{id}/reservations/mine` (#262). The handler asks Membership for the member behind the token's account id (an inactive membership may still cancel), calls `ClassSession.CancelReservation` and saves once, only on `Cancelled`; then publishes `ReservationMade` for a seat the first waitlist entry got (#192). No reservation or not a member: 404 `NoReservation`; unknown class session: 404 `ClassSessionNotFound`; Membership unavailable: 503 `MembershipUnavailable`; a lost save: 409 `ConcurrentChange` (#245) |
| Command | `Application/JoinWaitlistCommand` | `POST /class-sessions/{id}/waitlist` (#263). The handler asks Membership for the member behind the token's account id, then calls `ClassSession.JoinWaitlist` with the `MemberId` and saves once, only on `Joined`; 201 `{ "position" }` is the waitlist entry's place in `ClassSession.Waitlist`, 1 for the first. Not a member, not active, or a class session inside the member's pause period (as for a reservation, #537): 403 `MembershipNotActive` (a waitlist entry turns into a reservation by itself); Membership unavailable: 503 `MembershipUnavailable`; unknown class session: 404 `ClassSessionNotFound`; a rejection by the class session: 409 with the `WaitlistResult` name as `code`; a lost save: 409 `ConcurrentChange` (#245) |
| Command | `Application/LeaveWaitlistCommand` | `DELETE /class-sessions/{id}/waitlist/mine` (#264). The handler asks Membership for the member behind the token's account id (an inactive membership may still leave), calls `ClassSession.LeaveWaitlist` and saves once, only on `Left`: 204. No waitlist entry or not a member: 404 `NoWaitlistEntry`; unknown class session: 404 `ClassSessionNotFound`; Membership unavailable: 503 `MembershipUnavailable`; a lost save: 409 `ConcurrentChange` (#245) |
| Query | `Application/GetMyReservationsQuery` | `GET /reservations/mine` (#265), role `Medlem`. The handler asks Membership for the member behind the token's account id (active or not), then reads `IClassSessionRepository.GetUpcomingForMemberAsync`: the class sessions that start after now where the member has a reservation or a waitlist entry. 200 `{ reservations, waitlistEntries }`, each by start, with `classTypeName` and `centerName` from `IReferenceDataRepository` and a waitlist entry's `position` (1 for the first). An account that isn't a member: 200 with two empty lists; Membership unavailable: 503 `MembershipUnavailable` |
| Command | `Application/ScheduleClassSessionCommand` | `POST /class-sessions` (#238), role Træner or Admin. The handler saves a new class session through `IClassSessionRepository` when the start is after now, capacity and duration are at least 1, the instructor has a name and the center and class type are in the reference data. 201 with the class session; else 400 or 404. It does not check overlap |
| Command | `ClassSession.JoinWaitlist(memberId, clock)` | Returns `WaitlistResult.Joined`, `ClassSessionCancelled`, `MemberAlreadyHasReservation`, `MemberAlreadyOnWaitlist`, `ClassSessionNotFull` or `WaitlistClosed` |
| Command | `ClassSession.LeaveWaitlist(memberId)` | Returns `LeaveWaitlistResult.Left` or `NoWaitlistEntry`. Removes only that member's waitlist entry, keeps the order of the others, touches no reservation and raises no event; needs no clock |
| Command | `ClassSession.CancelReservation(memberId, clock)` | Returns `CancellationResult.Cancelled` or `NoReservation`. More than 2 hours before start the freed seat goes to the first waitlist entry; from 2 hours before start it frees the seat for anyone to reserve and expires the waitlist, as `CloseWaitlist` does (invariant 6, #610) |
| Command | `ClassSession.CloseWaitlist(clock)` | Returns `WaitlistClosingResult.Closed` or `TooEarly`. `Jobs/WaitlistClosingJob` calls it once a minute on every class session with waitlist entries and saves the closed ones; a save that loses to another request is closed on the next run (#314). The job runs when `WaitlistClosing:Enabled` is true (compose sets it). `CancelReservation` also closes the waitlist from 2 hours before start (#610), so the job is a backstop, not a precondition |
| Command | `ClassSession.Cancel(clock)` | Returns `CancelResult.Cancelled`: empties the reservations and the waitlist; `IsCancelled` becomes true. `AlreadyCancelled` on a cancelled class session and `ClassSessionStarted` from the start on (#538) change nothing and raise no `ClassSessionCancelled` |
| Command | `Application/CancelClassSessionCommand` | `POST /class-sessions/{id}/cancellation` (#239), role Træner or Admin. The handler calls `ClassSession.Cancel()` and saves once: 204. Unknown class session: 404 `ClassSessionNotFound`; already cancelled: 409 `ClassSessionAlreadyCancelled`; started: 409 `ClassSessionStarted` (#538). Neither saves. After the save it publishes `ClassSessionCancelled` (#242) |
| Command | `ClassSession.ChangeStart(newStart, clock)` | Returns `ChangeStartResult.Changed`, `ClassSessionCancelled`, `ClassSessionStarted` (from the start on, #538) or `StartNotInTheFuture`. Keeps the reservations and the waitlist; checks neither the 4 weeks nor the waitlist's closing time (#240) |
| Command | `Application/ChangeClassSessionStartCommand` | `PUT /class-sessions/{id}/start` with `{ "startsAt" }` (#241), role Træner or Admin. The handler calls `ClassSession.ChangeStart` and saves once: 204. Unknown class session: 404 `ClassSessionNotFound`; a refused start: 409 with the `ChangeStartResult` name; a lost save: 409 `ConcurrentChange` (#245). None of those saves. After the save it publishes `ClassSessionChanged` (#242) |
| Event | `ReservationCancelled` | Raised when a member gives up their seat. `IsLateCancellation` says whether it was a late cancellation. Published after the save (#242), see below |
| Event | `ReservationMade` | Raised when the first waitlist entry gets the freed seat. Published to RabbitMQ after the save (#192) by `Application/BookingEventPublisher`: for a direct seat by `ReserveSeatCommandHandler`, for a seat from the waitlist from `DomainEvents` by `CancelReservationCommandHandler`. A failed publish is logged and the change kept; no outbox, so that event is lost |
| Event | `WaitlistEntryExpired` | Raised for each waitlist entry removed when the waitlist closes |
| Event | `ClassSessionCancelled` | Raised when a class session is cancelled, with the member ids of every reservation and waitlist entry. Published after the save (#242), see below |
| Event | `ClassSessionChanged` | Raised when `ChangeStart` moves a class session, with the members who have a reservation (not the waitlisted), the previous and the new start. Published after the save (#242), see below |
| Event published | `ReservationCancelled` | Schema: `contracts/events/reservation-cancelled.schema.json`. Published by `CancelReservationCommandHandler`, before `ReservationMade` for a seat from the waitlist |
| Event published | `ClassSessionCancelled` | Schema: `contracts/events/class-session-cancelled.schema.json`. Published by `CancelClassSessionCommandHandler`, also when no member had a reservation or a waitlist entry |
| Event published | `ClassSessionChanged` | Schema: `contracts/events/class-session-changed.schema.json`. Published by `ChangeClassSessionStartCommandHandler` |

### Storage and HTTP (#171)

- **Repository:** `Application/IClassSessionRepository`; its MongoDB class `Repositories/ClassSessionRepository` is the only code that uses `MongoDB.Driver` (TEAM001). One document per class session in the `classSessions` collection, reservations and waitlist inside it. A `Version` field makes a save on a stale copy fail (optimistic concurrency), so two requests at once can't overbook (see concurrent changes under Aggregates). A document stored before #252 has no `InstructorName` and no `Duration`: it is read with the instructor `Unknown` and 60 minutes, so its reservations are kept and the service starts (#396). No migration rewrites it; the next save stores the defaults.
- **HTTP:** `Api/ReservationsController` for reservations, `Api/WaitlistController` for the waitlist and, for the class schedule (`GET` and `POST /class-sessions`), `Api/ClassScheduleController`. `GET /class-sessions?centerId=`, `POST /class-sessions` (#238), `POST /class-sessions/{id}/cancellation` (#239), `PUT /class-sessions/{id}/start` (#241), `POST /class-sessions/{id}/reservations`, `DELETE /class-sessions/{id}/reservations/mine`, `POST /class-sessions/{id}/waitlist`, `DELETE /class-sessions/{id}/waitlist/mine`, and in `Api/MyReservationsController` `GET /reservations/mine` (#265). A rule the aggregate rejects is a problem-details 404 or 409, never a 500: every `ReservationResult` and `WaitlistResult` value has its own case, and a value without one throws `UnreachableException` so a test catches it. `GET` is answered by `Application/GetClassSessionsQuery` and its handler (#254): only class sessions that start after now (strictly), by start, with `centerName` and `classTypeName` from `Application/IReferenceDataRepository` (the `centers` and `classTypes` collections; an unknown id gives an empty name). It keeps a cancelled class session in the list with `isCancelled: true` and `freeSeats: 0` (`ClassSession.FreeSeats`). `POST /class-sessions/{id}/reservations` needs a token with the role `Medlem` (`libs/FitLife.Authentication`, `Jwt:SigningKey` from Vault) and answers every rejection with a `code` (`Api/ReservationProblems`): 409 with the `ReservationResult` name. `DELETE /class-sessions/{id}/reservations/mine` needs the role `Medlem` too and takes the member from the token (#262). `POST /class-sessions/{id}/waitlist` needs the role `Medlem`, takes the member from the token (#263) and answers every rejection with a `code`: 409 with the `WaitlistResult` name. `DELETE /class-sessions/{id}/waitlist/mine` needs the role `Medlem` too, takes the member from the token (#264), and answers 404 or 503 with a `code`.
- **Configuration:** `MongoDb:Host`, `MongoDb:Port`, `MongoDb:Database`, `MongoDb:Username`, `MongoDb:Password` (Vault, #17) and the optional `MongoDb:AuthSource` (default: the database), as IdentityService (#253). `Seed:Enabled` loads the demo data at start-up (`Seed/ClassSessionSeeder`, #255): the centres "FitLife Center 1" to "6" and three class types (through `Application/IReferenceDataWriter`, the only writer of reference data), and two class sessions per centre and day for days 1 to 27, so each can be reserved. Every run tops the schedule up to 4 weeks from its own now and keeps what is stored, reservations included: seeded class sessions have ids made from their date, centre and slot. On in compose and in the `http` launch profile. It runs in the background (`BackgroundService`), and `/health` is unhealthy until it has finished (`Seed/ClassSessionSeedHealthCheck`), so `docker compose up --wait` and `api-tests` wait for the demo data. A failed seed is logged as one error; the service keeps running without the demo data, and `/health` stays unhealthy.
- **Events:** `ReservationMade` (#192), `ReservationCancelled`, `ClassSessionCancelled` and `ClassSessionChanged` (#242) are published through `Application/BookingEventPublisher` after the save (`RabbitMq:HostName`/`Port` in compose; user and password from Vault). A failed publish is logged and the change kept; no outbox, so that event is lost. `WaitlistEntryExpired` stays inside Booking. A reservation stored before #192 has no id: it gets one when read, and the next save stores it. The Booking → Notification flow is tested in `tests/FitLife.Flows.IntegrationTests`.

## Talks to

The relations (Membership upstream, Notification downstream) are in the context map.

| Other context / system | How | Pattern | Why |
|---|---|---|---|
| Membership | REST: `GET members/by-account/{accountId}` with the member's own token passed on (`Clients/MembershipClient`, `IMembershipClient`). Address `Membership:BaseUrl`; time-out, retry and circuit breaker from `AddStandardResilienceHandler()` | Open Host Service (Membership upstream) | Who the member behind an account is, whether the membership is active, and its pause period (`pausedFrom`, `pausedTo`, null or missing when there is none, #537), before a reservation or a waitlist entry (#256, used by #260). The answer is found, not a member, or unavailable, never an exception |
| Notification | RabbitMQ: `ReservationMade` (`contracts/events/reservation-made.schema.json`), `ReservationCancelled` (`reservation-cancelled.schema.json`), `ClassSessionCancelled` (`class-session-cancelled.schema.json`) and `ClassSessionChanged` (`class-session-changed.schema.json`) through `IEventPublisher` (`libs/FitLife.Messaging`) | Customer–Supplier, events (context map) | Tells Notification what happened to members' seats and class sessions (#192, #242). Booking doesn't wait for Notification |

## Rules for this folder

- Other services are reached over HTTP or RabbitMQ events only, never by a `ProjectReference` (FITLIFE001).
- `/health` stays mapped. `docker compose up --wait` and the Azure probes use it.
- The OpenAPI document and Scalar are mapped in Development only (course rule #7). `ApiDocumentationTests` checks it.
