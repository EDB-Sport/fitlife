# Training (`src/TrainingService/`)

## Purpose

Personal training between a member and their personlige træner: the trainer's ledige tider, the PT-forløb with its træningspas, and the member's Samtykke to share health data. Core subdomain, with consent for health data as its supporting part (`docs/domain/CONTEXT-MAP.md`). Since #1109 the service runs; #1110 built the Træner's calendar, and #1112 the Samtykke and the log of helbredsdata reads. The rest of the model below is what #1110 to #1118 build, one invariant and test at a time.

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
| Øvelse | One exercise in the træningsdata: name, sets, repetitions and load in kilograms (#1113) | `Exercise` |
| Helbredsdata | Health data on a træningspas, e.g. pulse and weight; shared only with Samtykke (#1112, #1113) | `HealthData` |
| Samtykke | A member's permission to share their helbredsdata with one personlig træner, named by the trainer's account id (#1112). It can be withdrawn and given again | `Consent` |
| Læsning af helbredsdata | One read of a member's helbredsdata: who read them and when, logged for the member (#1112) | `HealthDataRead` |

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
- **Started by the trainer** (#1331, Lucas's decision on #1111): the trainer starts it with a member and adds its træningspas. The time itself is booked in Booking, as a class session with one seat (#1143, #1144); Training books nothing

### `Consent` (aggregate root)

- **Referenced by Id only:** `MemberId`, the trainer's account id. One per member and trainer. Given and withdrawn by the member; only that trainer reads helbredsdata, and only while it is given. Lucas's decision on #1112: a Samtykke names one trainer, because a consent that follows whoever the member's trainer becomes is not specific enough for health data (GDPR)
- **Reads:** each read of helbredsdata is a `HealthDataRead` (member, who, when) in the member's log; a refused read is not logged

**Invariants.** Each feature issue adds its rows, with the method that guards it and the unit test.

| # | Invariant | Guarded by method | Unit test |
|---|---|---|---|
| 1 | A ledig tid starts after now (#1110) | `TrainerCalendar.Add` | `TrainerCalendarTests.Add_AStartNotAfterNow_IsRejected` |
| 2 | A ledig tid lasts from one minute to four hours (#1110) | `TrainerCalendar.Add` | `TrainerCalendarTests.Add_ALengthOutsideOneMinuteToFourHours_IsRejected` |
| 3 | No two ledige tider of one personlig træner overlap, at any centre; times that only touch are fine (#1110) | `TrainerCalendar.Add` | `TrainerCalendarTests.Add_ATimeThatOverlapsAnother_IsRejected` |
| 4 | A ledig tid a member has picked is not removed (#1110) | `TrainerCalendar.Remove` | `TrainerCalendarTests.Remove_ATimeAMemberHasPicked_IsRejectedAndStays` |
| 5 | A Samtykke is one member's, to one trainer (#1112) | `Consent.Give` | `ConsentTests.Give_WithoutAMemberOrATrainer_IsRefused` |
| 6 | No helbredsdata without a given Samtykke to the account that reads; every read is logged with who and when (#1112) | `Consent.LetsRead`, `Consent.ReadHealthData` | `ConsentTests.LetsRead_AnotherTrainer_IsRefused`, `ConsentTests.LetsRead_AfterTheWithdrawal_IsRefused`, `ConsentTests.ReadHealthData_ByTheTrainer_IsLoggedWithWhoAndWhen` |
| 7 | A withdrawal stands until the member gives it again; giving it while it is given keeps its time and saves nothing, and a save on a copy read before another request's save is refused with 409 `ConcurrentChange` (#1112) | `Consent.Withdraw`, `Consent.GiveAgain`, `MongoConsentRepository.SaveAsync` (version) | `ConsentTests.Withdraw_AConsentWithdrawnBefore_ChangesNothing`, `ConsentTests.GiveAgain_WhileGiven_KeepsWhenItWasGiven`, `MongoConsentRepositoryTests.SaveAsync_ACopyReadBeforeAWithdrawal_ThrowsAndTheWithdrawalStands` |
| 8 | A PT-forløb is one member's, with one trainer; there is one per member and trainer (#1331) | `TrainingProgram.Start`, and the store's key | `TrainingProgramTests.Start_WithoutAMemberOrATrainer_IsRefused`, `MongoTrainingProgramRepositoryTests.SaveAsync_ASecondNewProgramForTheSameMemberAndTrainer_IsAConflict` |
| 9 | Only the PT-forløb's trainer adds a træningspas (#1331) | `TrainingProgram.AddSession` | `TrainingProgramTests.AddSession_ByAnotherTrainer_IsRefusedAndNothingIsAdded` |
| 10 | Only the PT-forløb's trainer writes a træningspas's træningsdata and helbredsdata (#1113) | `TrainingProgram.RecordTrainingData`, `TrainingProgram.RecordHealthData` | `TrainingSessionDataTests.RecordTrainingData_ByAnotherTrainer_IsRefusedAndNothingIsRecorded`, `TrainingSessionDataTests.RecordHealthData_ByAnotherTrainerWithTheirOwnSamtykke_IsRefused` |
| 11 | No helbredsdata are written without the member's Samtykke, given now, to the trainer who writes (#1113) | `TrainingProgram.RecordHealthData` | `TrainingSessionDataTests.RecordHealthData_WithoutASamtykke_IsRefusedAndNothingIsRecorded`, `TrainingSessionDataTests.RecordHealthData_AfterTheSamtykkeIsWithdrawn_IsRefused`, `TrainingSessionDataTests.RecordHealthData_WithASamtykkeToAnotherTrainerOrFromAnotherMember_IsRefused` |
| 12 | Træningsdata have a complete exercise (a name, at least one set and repetition, no negative load) or a note; helbredsdata have a pulse or a weight, each above 0 (#1113) | `TrainingData.Of`, `HealthData.Of` | `TrainingSessionDataTests.TrainingDataOf_AnExerciseWithoutANameOrWithoutSetsOrRepetitionsOrWithANegativeLoad_IsNone`, `TrainingSessionDataTests.HealthDataOf_NoValueOrAValueThatIsNotPositive_IsNone` |
| 13 | A PT-forløb is active while it started, or has a træningspas, less than four weeks (28 days) before now or later, so a coming træningspas keeps it active; otherwise its member is one of the trainer's former members (#1115, the rule decided in its PR) | `TrainingProgram.IsActive` | `TrainingProgramActiveTests.IsActive_WithTheLastTrainingSessionFourWeeksAgo_IsFormer`, `TrainingProgramActiveTests.IsActive_StartedLongAgoWithAComingTrainingSession_IsActive` |

## Commands, queries and events

| Command or query | Endpoint | Who | Guards |
|---|---|---|---|
| Add a ledig tid (#1110) | `POST /available-times` | Træner, Admin: the token's own calendar | Invariants 1 to 3 |
| List own ledige tider (#1110) | `GET /available-times/mine` | Træner, Admin | Upcoming ones only: a time that has ended is left out |
| Remove a ledig tid (#1110) | `DELETE /available-times/{id}` | Træner, Admin: the token's own calendar | Invariant 4 |
| Start a PT-forløb (#1331) | `POST /training-programs` | Træner, Admin: as its trainer | Invariant 8 |
| List own PT-forløb (#1331) | `GET /training-programs` | Træner, Admin | Only the token's own; each says whether it is active (`active`, invariant 13, #1115) |
| Add a træningspas (#1331) | `POST /training-programs/{memberId}/sessions` | Træner, Admin: to their own PT-forløb with the member | Invariant 9 |
| List the member's PT-forløb (#1331) | `GET /training-programs/mine` | Medlem: the member behind the token, from Membership | – |
| Write a træningspas's træningsdata (#1113) | `PUT /training-programs/{memberId}/sessions/{sessionId}/training-data` | Træner, Admin: on their own PT-forløb with the member | Invariants 10, 12 |
| Write a træningspas's helbredsdata (#1113) | `PUT /training-programs/{memberId}/sessions/{sessionId}/health-data` | Træner, Admin: on their own PT-forløb, with the member's Samtykke to them | Invariants 10 to 12. A trainer's list of PT-forløb carries the træningsdata, never the helbredsdata; the member's own list does (#1114) |

- Samtykke commands (#1112, `MyConsentsHandler`): give a Samtykke to a trainer, withdraw it. Queries: the member's given Samtykke, the member's log of helbredsdata reads.
- A trainer's read of a member's helbredsdata (`ReadHealthDataHandler`, #1112): refused without the Samtykke, logged with it. The helbredsdata themselves are written with #1113 (above).
- The member's own view and export (#1114, `TrainingProgramsHandler`): `GET /training-programs/mine` shows each træningspas with its træningsdata and helbredsdata; `GET /training-programs/mine/export` is all of it as a JSON file, and is logged as a `HealthDataRead` by the member's own account. JSON, not CSV, because the data nest (PT-forløb, træningspas, øvelser) and another app reads them without a column scheme.

No events yet. Events go into `docs/domain/CONTEXT-MAP.md` section 5 when they are built (#1116 publishes the first).

## Talks to

| Other context / system | How | Pattern | Why |
|---|---|---|---|
| Identity | The token | Shared kernel (`libs/FitLife.Authentication`) | Who the trainer or member is, and their roles |
| Membership | REST (`GET members/by-account/{accountId}`, with the member's own token) | Customer–Supplier | The `MemberId` of the account behind a member's request (#1112), as Booking and Notification ask |

## Rules for this folder

- Helbredsdata are never returned or logged without a given Samtykke (principle P4 in the target architecture).
- One database, `training`, user `training-svc` (deploy/compose); MongoDB types stay in `Repositories/` (TEAM001).
