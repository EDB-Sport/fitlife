# Training (`src/TrainingService/`)

## Purpose

Personal training between a member and their personlige træner: the trainer's ledige tider, the PT-forløb with its træningspas, and the member's Samtykke to share health data. Core subdomain, with consent for health data as its supporting part (`docs/domain/CONTEXT-MAP.md`). Since #1109 the service runs, and since #1110 it holds the Træner's calendar; the model below is what #1110 to #1118 build, one invariant and test at a time.

## Language in this context

The full rows, with the names to avoid, are in `GLOSSARY.md`.

| Term | Meaning here | In code |
|---|---|---|
| Personlig træner | An account with the role Træner, in this context the trainer of one or more PT-forløb | `PersonalTrainer` (the account id from the token) |
| Ledig tid | A time in a trainer's calendar, at one centre, that a member can pick (#1110, #1111) | `AvailableTime` |
| Trænerkalender | One personlig træner's ledige tider, in one place; no two of them overlap, at any centre (#1110) | `TrainerCalendar` |
| PT-forløb | One member's series of training sessions with one personlig træner, with follow-up | `TrainingProgram` |
| Træningspas | One training session in a PT-forløb: a ledig tid a member got, and what was trained | `TrainingSession` |
| Træningsdata | What was trained on a træningspas: exercises, sets, loads, notes (#1113) | `TrainingData` |
| Helbredsdata | Health data on a træningspas, e.g. pulse and weight; shared only with Samtykke (#1112, #1113) | `HealthData` |
| Samtykke | A member's permission to share their helbredsdata with their personlige træner. It can be withdrawn | `Consent` |

Words from other contexts that we do **not** use here:

- *"Booking", "Reservation"*: those are Booking's seats on a class session. A member who picks a ledig tid gets a træningspas, never a reservation.
- *"Medlem"*: Training keeps only the `MemberId` that Membership gives an account; the member and their membership stay in Membership.

## Aggregates

### `TrainerCalendar` (aggregate root)

- **Children:** `AvailableTime` (start, duration, `CenterId`), picked or not. The Træner's calendar is `TrainerCalendar` in the glossary, one per `PersonalTrainer`
- **Referenced by Id only:** the trainer's account id (Identity), `CenterId` and `MemberId` of the member who picked a time

### `TrainingProgram` (aggregate root)

- **Children:** `TrainingSession`, with its `TrainingData` and `HealthData`
- **Referenced by Id only:** `MemberId` (Membership), the trainer's account id (Identity)

### `Consent` (aggregate root)

- **Referenced by Id only:** `MemberId`, the trainer's account id. Given and withdrawn by the member; the trainer reads helbredsdata only while it is given

**Invariants.** Each feature issue adds its rows, with the method that guards it and the unit test.

| # | Invariant | Guarded by method | Unit test |
|---|---|---|---|
| 1 | A ledig tid starts after now (#1110) | `TrainerCalendar.Add` | `TrainerCalendarTests.Add_AStartNotAfterNow_IsRejected` |
| 2 | A ledig tid lasts from one minute to four hours (#1110) | `TrainerCalendar.Add` | `TrainerCalendarTests.Add_ALengthOutsideOneMinuteToFourHours_IsRejected` |
| 3 | No two ledige tider of one personlig træner overlap, at any centre; times that only touch are fine (#1110) | `TrainerCalendar.Add` | `TrainerCalendarTests.Add_ATimeThatOverlapsAnother_IsRejected` |
| 4 | A ledig tid a member has picked is not removed (#1110) | `TrainerCalendar.Remove` | `TrainerCalendarTests.Remove_ATimeAMemberHasPicked_IsRejectedAndStays` |

## Commands, queries and events

| Command or query | Endpoint | Who | Guards |
|---|---|---|---|
| Add a ledig tid (#1110) | `POST /available-times` | Træner, Admin: the token's own calendar | Invariants 1 to 3 |
| List own ledige tider (#1110) | `GET /available-times/mine` | Træner, Admin | Upcoming ones only: a time that has ended is left out |
| Remove a ledig tid (#1110) | `DELETE /available-times/{id}` | Træner, Admin: the token's own calendar | Invariant 4 |

No events yet. Events go into `docs/domain/CONTEXT-MAP.md` section 5 when they are built (#1116 publishes the first).

## Talks to

| Other context / system | How | Pattern | Why |
|---|---|---|---|
| Identity | The token | Shared kernel (`libs/FitLife.Authentication`) | Who the trainer or member is, and their roles |
| Membership | REST, when built | Customer–Supplier | The `MemberId` of an account, as Booking asks |

## Rules for this folder

- Helbredsdata are never returned or logged without a given Samtykke (principle P4 in the target architecture).
- One database, `training`, user `training-svc` (deploy/compose); MongoDB types stay in `Repositories/` (TEAM001).
