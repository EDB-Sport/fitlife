# Glossary: the ubiquitous language of FitLife Digital

> Rules: `docs/METHODOLOGY.md` sections 6 and 11.
> The rows below are the first terms the context map needs (ADR 007). Kinds are a first guess and are settled per context in its `CONTEXT.md`, when the context's tactical model is made (METHODOLOGY section 11). Sources are explained at the top of `docs/domain/CONTEXT-MAP.md`.

People and agents use these words, and only these words, in code, tests, issues, PRs and prompts.

## How to use it

- **Add the term first.** A new domain concept gets its row in the same PR that introduces it, before or together with the code.
- **One meaning per row.** If a word means different things in two bounded contexts, it gets two rows, one for each context. That's the language test from IT-arkitektur M4.
- **Don't rename the columns.** The TEAM008 analyzer checks public types in `*.Models`, `*.Domain` and `FitLife.Messaging.Events` against the **In code** column.
- **Term is the Danish word the business uses.** It is the word in the report, the user journey and conversations with FitLife. **In code** is the English name we use in C#, APIs and event names. Where a Danish Term is spelled like an English name in its own **Avoid** cell (Booking), Avoid means the name in code: the Danish text says *booking*, the code says `Reservation`.
- **Avoid** lists the synonyms nobody may use for this concept. If an agent writes one of them, the reviewer asks for the glossary name.
- **schema.org** is the type the English name is taken from (course rule #5). Write `–` if none fits.
- **Kind** is one of: `Aggregate root`, `Entity`, `Value object`, `Domain event`, `Command`, `Query`, `Domain service`, or `Term` for a word that is not a type. A `Term` has `–` in **In code**; it gets a code name when it becomes a type.

## Terms

| Term | Meaning | In code | schema.org | Context | Kind | Avoid |
|---|---|---|---|---|---|---|
| Medlem | A person with a membership at FitLife, identified by a member id | `Member` | Person | Membership | Aggregate root | User, Customer, Client, Kunde |
| Medlemskab | A member's agreement with FitLife: membership type, status and start date. A binding period is not in the PoC (`src/MembershipService/CONTEXT.md`) | `Membership` | ProgramMembership | Membership | Aggregate root | Subscription, Contract, Plan |
| Medlemstype | The kind of membership offered. The case has exactly one today [PB p. 3]; more are a TO-BE choice. Staff hold a Personalemedlemskab | `MembershipType` | – | Membership | Value object | Plan, Tier, Product |
| Personalemedlemskab | The free membership of a Træner or Admin, also one who was a paying member before; it can't be cancelled: Aktiv from the start, never charged (#1140). It ends (Afsluttet) the day the account's last staff role is taken away; the account keeps its log-in and Medlem (#1162) | `MembershipType.Staff` | – | Membership | Value object | Staff discount, Employee plan |
| Medlemskabets tilstand | Where a membership is in its life: Aktiv, Pause, Betaling mangler, Opsagt, Afsluttet. Aktiv and Opsagt give access and the right to book: a member who has given notice keeps the membership they had until it ends after the last training day (#913, #203), so not while a fee is owed or inside a pause period | `MembershipStatus` | – | Membership | Value object | State, Phase, Active flag |
| Pause | A period, both days included, in which the membership gives no access and no right to book (UC6): an Aktiv membership has the tilstand Pause inside it, while an Opsagt one stays Opsagt until its last training day. Announced by Medlemskab pauset. Membership keeps it; Booking reads it to refuse a reservation inside it | `Membership.PausedFrom`, `PausedTo` | – | Membership | Value object | Freeze, Suspension, Frys |
| Sidste træningsdag | The last day of a Medlemskab opsagt: Opsagt keeps the right to book until and including it, unless a fee is owed or it is inside a pause period, and the membership is Afsluttet the day after (#913). A paid declined charge doesn't change it (#920). Booking keeps it to free the member's reservations and Ventelisteplads entries after it (#913) | `Membership.LastTrainingDay` | – | Membership | Term | End date, Expiry date |
| Konto | The log-in identity of a person: e-mail address (the log-in name), password hash and roles | `Account` | – | Identity | Aggregate root | User, Member, Login |
| Rolle | What an account may do: Medlem, Træner or Admin, carried as a claim in the token. Træner and Admin bring Medlem with them | `Role` | Role | Identity | Value object | Permission, Group, UserType |
| Personale | The people who run the centre: an account with the role Træner or Admin. Admin may do everything Træner may. A staff role brings Medlem with it, so staff are always members (#1140) | `Staff` | – | Identity | Value object | Staff role, Employee |
| Demo-konto | A test account, one per role, that Identity seeds for the demo and the Postman collections (#237) | `DemoAccountSeeder` | – | Identity | Term | Test user, Fake account |
| Log ind | A person gives the e-mail address and the password of their account and gets a token | `LogInCommand` | – | Identity | Command | Sign in, Log on |
| Token | The signed JWT a log-in gives: the account id (`sub`) and its roles as claims, checked by every service | `TokenWriter` | – | Identity | Term | Session token |
| Center | One of FitLife's six centres [PB p. 3] | `Center` | ExerciseGym | Booking | Entity | Gym, Location, Club, Site |
| Holdtype | A kind of class that recurs in the schedule, e.g. spinning or yoga | `ClassType` | – | Booking | Entity | Activity, Program, Course |
| Hold | One scheduled run of a class: centre, class type, instructor, start time, duration and capacity | `ClassSession` | Event | Booking | Aggregate root | Session, Class, Lesson, Event |
| Personlig træningstid | A Hold of the Holdtype "Personlig træning": 30 minutes with one Træner, one seat and no waitlist. The Træner opens the times and one member books each | `PersonalTraining` | – | Booking | Term | PT session, Appointment, Slot |
| Holdplan | The class schedule: the upcoming Hold of every centre, one row per Hold, as the portal's "Holdplan" shows it | `ClassScheduleController`, `GetClassSessionsQuery` | – | Booking | Term | Timetable, Calendar |
| Starttid | When a class session starts: a date and a time with an offset (ISO 8601). `startTime` in JSON and event contracts | `StartTime` | DateTime | Booking | Value object | StartDate, StartsAt, Begin, Time, Date |
| Kapacitet | How many members can have a reservation on one class session | `Capacity` | – | Booking | Value object | Seats, Size, Max, Limit |
| Holdoplysninger | A class session's centre, class type, instructor and duration. Its start time is Starttid | `ClassSessionDetails` | – | Booking | Value object | Info, Metadata, Description |
| Booking | A member's seat on one class session. The portal's word is Tilmeld for the button, and its page Mine hold lists the member's bookings (#1104) | `Reservation` | Reservation | Booking | Entity | Booking (as a name in code), Signup, Enrollment |
| Ventelisteplads | A member's place in the queue for a full class session, first come first served | `WaitlistEntry` | – | Booking | Entity | Queue, Standby, Waiting |
| Venteliste | The list of Ventelisteplads entries on a full Hold, first come first served. It closes 2 hours before the Hold starts: from then no entry is added, a freed seat is not handed on, and the entries left expire as Ventelisteplads udløbet (#314, #610) | `ClassSession.Waitlist` | – | Booking | Term | Queue, Standby, Waiting list |
| Sen afmelding | A cancellation less than two hours before the class session starts. No consequence: `IsLateCancellation` is published on `ReservationCancelled` for a later consumer, and the PoC keeps no statistics (#1126). A seat from the waitlist is never late | `ReservationCancelled.IsLateCancellation` | – | Booking | Term | Late cancel, No-show |
| Instruktør | The trainer who leads a class session. Booking knows the instructor's name, which isn't blank, and the account id of a Træner with a log-in, so a Træner sees and changes their own class sessions; there is no id on older class sessions | `Instructor` | Person | Booking | Value object | Trainer, Coach, Teacher |
| Personalekonto | The account of the Personale who asks Booking for a change: the account id and whether it is an Admin. A Træner may change only their own class sessions, an Admin all of them | `StaffAccount` | – | Booking | Value object | Caller, Current user, Employee |
| Personlig træner | A trainer in a personal training programme with one member | `PersonalTrainer` | Person | Training | Entity | Instructor, Coach, PT |
| Træningspas | One completed training session in a personal training programme | `TrainingSession` | ExerciseAction | Training | Entity | Session, Workout, Visit |
| PT-forløb | A personal training programme: one member's series of training sessions with their personal trainer, with follow-up | `TrainingProgram` | ExercisePlan | Training | Aggregate root | Course, Plan, Package |
| Samtykke | A member's permission to share their helbredsdata with one personlig træner, named by the trainer's account id, so it never follows whoever the member's trainer becomes. Given and withdrawn by the member (#1112, principle P4 in the target architecture) | `Consent` | – | Training | Aggregate root | Permission, Approval, Acceptance |
| Ledig tid | A time in a trainer's calendar, at one centre, that a member can pick for a træningspas (#1109) | `AvailableTime` | – | Training | Entity | Slot, Opening, Availability |
| Træningsdata | What was trained on a træningspas: exercises, sets, loads and notes (#1109) | `TrainingData` | – | Training | Value object | Workout log, Exercise data |
| Helbredsdata | Health data on a træningspas, e.g. pulse and weight. Read by a personlig træner only with the member's Samtykke to that trainer, and every read is logged for the member (#1109, #1112) | `HealthData` | – | Training | Value object | Medical data, Vitals |
| Læsning af helbredsdata | One read of a member's helbredsdata: who read them and when. The member sees every read; a read without a given Samtykke is refused and not logged (#1112, principle P4) | `HealthDataRead` | – | Training | Value object | Access log entry, Audit record |
| Adgangsbrik | The key fob a member uses to get into a centre. Today the 2012 system handles the key fobs [PB p. 4] (NEXT) | `KeyFob` | – | Access | Entity | Key card, Tag, Badge |
| Check-in | One registered entry of a member into a centre (NEXT) | `CheckIn` | CheckInAction | Access | Entity | Visit, Entry, Scan |
| Notifikation | One message to one member about something that happened, with its delivery log | `Notification` | – | Notification | Aggregate root | Message, Alert, Push |
| Notifikationslog | The delivery log: the Notifikationer a member has got, newest first, read in the portal's Notifikationslog: all of them by an Admin, only those from Booking by a Træner | `NotificationEndpoints` | – | Notification | Term | Message log, Notification history |
| Booking oprettet | A member got a seat on a class session, directly or from the waitlist | `ReservationMade` | – | Booking | Domain event | BookingCreated, ReservationAdded |
| Booking afmeldt | A member gave up their seat | `ReservationCancelled` | – | Booking | Domain event | BookingDeleted, ReservationRemoved |
| Ventelisteplads udløbet | The waitlist closed 2 hours before start, and a member's waitlist entry was removed without a seat | `WaitlistEntryExpired` | – | Booking | Domain event | WaitlistEntryRemoved, WaitlistEntryDeleted, QueueExpired |
| Hold aflyst | A class session will not take place | `ClassSessionCancelled` | – | Booking | Domain event | ClassDeleted, SessionRemoved |
| Hold ændret | A class session got a new start time | `ClassSessionChanged` | – | Booking | Domain event | ClassUpdated, SessionEdited |
| Indmeldelse | A person with an account joins FitLife with their token and gets a member and a membership (UC5). The membership starts as Betaling mangler (`PaymentMissing`) and becomes Aktiv when the first fee is paid. The first fee is pro rata: the monthly fee times the days left of the joining month, the joining day included, divided by the days in the month, rounded to whole øre (#1294, `Membership.FirstFee`) | `JoinMembershipCommand` | JoinAction | Membership | Command | Signup, Registration, Subscribe, Enroll |
| Betalingsudbyder | The external payment provider that charges the membership fee. Outside FitLife Digital, behind an anticorruption layer; a Postman Mock Server in the PoC | `IPaymentProvider` | – | Membership | Domain service | Payment gateway, PSP, Acquirer |
| Opkrævning | The charge of one month's fee for a membership, on the first day of the month, paid or declined. At most one per membership per month (UC18). Always the full fee; only the first fee at Indmeldelse is pro rata (#1294) | `MembershipCharge` | – | Membership | Value object | Billing, Invoice, Renewal |
| Skyldig opkrævning | A declined monthly charge that a cancelled membership still owes and can pay; the last training day doesn't change (#920) | – | – | Membership | Term | Debt, Arrears, Outstanding balance |
| Betaling i gang | A member's payment of a missing fee that has started and not been answered by the payment provider yet. Only one at a time: a second request for the same fee isn't charged (#946) | `Membership.PaymentStartedAt` | – | Membership | Term | Lock, Pending payment, Payment session |
| Betalingsfrist | The day a membership with Betaling mangler passes its payment deadline, 7 days after payment went missing; from that day the member's reservations and waitlist entries are freed (#1023) | `Membership.PaymentDeadline` | – | Membership | Term | Due date, Grace period, PaymentDueDate |
| Medlemskab pauset | A membership is on pause for a period | `MembershipPaused` | – | Membership | Domain event | MembershipFrozen, Suspended |
| Medlemskab opsagt | A member has given notice; the membership ends after the notice period | `MembershipCancelled` | – | Membership | Domain event | MembershipDeleted, Unsubscribed |
| Opsigelse trukket tilbage | A member takes back their cancellation, up to and including the last training day: Opsagt is Aktiv again, or Betaling mangler again with its missing fee and payment deadline, and has no last training day (#1289, decided in #1228) | `MembershipCancellationWithdrawn` | – | Membership | Domain event | Uncancel, Reactivation, MembershipReactivated, Fortrydelse |
| Betaling fejlet | A charge for the membership fee did not go through | `PaymentFailed` | – | Membership | Domain event | ChargeError, PaymentDeclined |
| Betalingsfrist overskredet | A membership has been Betaling mangler for 7 days; announced once, and the membership is kept (#754) | `PaymentDeadlinePassed` | – | Membership | Domain event | PaymentOverdue, PaymentExpired, MembershipSuspended |

## Words that mean different things in different contexts

From the language test, the first step of the domain model (METHODOLOGY section 11). Each line here points at a context boundary, except *hold* (see the note under the table). The references point to the user interviews (*Brugerinddragelse: Unge medlemmer i FitLife Fitness*, on the group's Drive; I1 Freja, I2 Mikkel, I3 Amira, I4 Jonas), with a short quote for each.

| Word | Meaning in context A | Meaning in context B | Names in code |
|---|---|---|---|
| hold | Booking, planning: a kind of class that recurs every week, the class the informant goes to every Tuesday or "is on" [I1: "det der "Power Circuit"-hold om tirsdagen"; I3: "Jeg går på yoga og på et styrkehold, der hedder "Strong & Stable""] | Booking, reservations: one run of a class that can be full [I1: "Hvis holdet er fuldt, laver vi bare lidt løbebånd og maskiner"; I3: "Det første hold, jeg prøvede at komme på, var fyldt"]. A third meaning, the regular group of people on a class who know each other [I3: "På yogaholdet kender vi hinanden"; I4: "Jeg havde en fast gruppe på cirkeltræningen"], points at a later Engagement context | `ClassType` / `ClassSession` / (Engagement, LATER) |
| træner | Booking: the instructor who leads a class [I3: "instruktøren tog sig af mig og viste mig, hvordan jeg kunne tilpasse øvelserne"] and knows the members' names [I1: "Louise, der har spinning, … kan altid huske mit navn"; I4: "trænerne kunne se én og råbe "kom så, Jonas!""] | Training: the personal trainer in a programme with one member, with data, exercises and follow-up [I2: "han skrev mine tal ind i et Excel-ark på sin egen computer"; I3: "Jeg fik mine øvelser på et printet ark … Der var ingen opfølgning"] | `Instructor` / `PersonalTrainer` |
| medlem | Identity: anyone who can log in, including the role "Medlem" | Membership: a person who has joined, pays and has a key fob [PB p. 4; I1: "Jeg fik en brik, og så var det det"]. Booking only sees a participant with a seat | `Account` (with `Role`) / `Member`, referenced as `MemberId` |
| session | Training: one personal training session in a programme [I3: "Jeg havde et skulderforløb med Henrik for et år siden, ti sessioner"] | Identity: a logged-in browser session | `TrainingSession` / – (no type in Identity yet) |

**Bare "hold" is ambiguous, and it is not a boundary.** The informants use it both for the weekly class and for one run of it (first line of the table). In this glossary `Holdtype` is the weekly class (`ClassType`) and `Hold` is one run of it (`ClassSession`). Both belong to Booking, because ADR 007 keeps class scheduling and booking in one context. Say which of the two you mean.
