# Notification (`src/NotificationService/`)

> From `docs/templates/CONTEXT.md`. Keep it under about 80 lines, and update it in the same PR that changes the model.

## Purpose

Member communication, a supporting subdomain: tells a member about what happened in Booking and Membership (context map). In the PoC the messaging channels are only logged (CONTEXT-MAP section 4).

## Language in this context

| Term | Meaning here | In code |
|---|---|---|
| Notifikation | One message to one member about one event. Stored, so the same event never gives two | `Notification` |
| Notifikationslog | The delivery log: a member's Notifikationer, newest first, read in the portal's Notifikationslog: all of them by an Admin, only the Booking ones by a Træner (#1278) | `NotificationEndpoints` |
| Notifikation fra træner | A Notifikation a personlig træner writes to one of their members, or to each active one (#1118); it says who sent it. Only to the trainer's own members, as Training lists them | `Notification.FromTrainer`, kind `TrainerNotification` |
| Booking oprettet | Booking's event: a member got a seat. Read only, Booking owns it | `ReservationMade` |
| Booking afmeldt | Booking's event: a member's reservation is cancelled. A Sen afmelding gets the same text | `ReservationCancelled` |
| Hold aflyst | Booking's event: a class session will not take place; everyone reserved or waitlisted is told | `ClassSessionCancelled` |
| Hold ændret | Booking's event: a class session got a new start; everyone reserved or waitlisted is told and keeps the reservation or waitlist entry (#1025) | `ClassSessionChanged` |
| Medlemskab pauset | Membership's event: a membership is on pause for a period; the member is told both days | `MembershipPaused` |
| Medlemskab opsagt | Membership's event: a member gave notice; the member is told the last training day | `MembershipCancelled` |
| Opsigelse trukket tilbage | Membership's event: a member took the cancellation back; the member is told "Din opsigelse er trukket tilbage. Dit medlemskab fortsætter." (#1291) | `MembershipCancellationWithdrawn` |
| Betaling fejlet | Membership's event: a charge of the fee did not go through; the member is told, with no deadline (not in the PoC) | `PaymentFailed` |
| Betalingsfrist overskredet | Membership's event: a membership has been Betaling mangler for 7 days; the member is told the payment is still missing and their upcoming reservations and waitlist entries are freed | `PaymentDeadlinePassed` |

Words we do **not** use here: *message*, *alert*, *push* for a notification (GLOSSARY Avoid column). "Message" means only the RabbitMQ message that carries an event.

## Aggregates

Plain types, no `*.Domain` layer yet (METHODOLOGY 11.2 rule 8): the only rule so far is idempotency.

### `Notification`

- **Referenced by Id only:** `MemberId` (Membership), the event's `ReservationId` or `ClassSessionId` (Booking)

| # | Invariant | Guarded by | Unit test |
|---|---|---|---|
| 1 | One event gives at most one notification per member | `Notification.Id` is the key the event's schema names (contracts/events/README.md), with the member id for an event that lists members; `INotificationRepository.TryAddAsync` refuses a second one (MongoDB `_id`) | `HandleAsync_TheSameReservationTwice_LogsOneNotification`, `HandleAsync_ClassSessionCancelledTwice_StoresNothingNew`, `HandleAsync_SameEventTwice_StoresOneNotification` (each Membership event) |

**At most once, for now.** The notification is stored first and then sent (logged). If the process stops between the two, the redelivered event finds it stored and nothing is sent. Fine while sending is a log line; a real channel (SMS, e-mail, push) has to store after sending, or store a status.

## Commands, queries and events

| Kind | Name | Notes |
|---|---|---|
| Event (consumed) | `ReservationMade` | Queue `notification.reservation-made`. Logs one line with the member id and the correlation ID, and stores the notification with its kind (`ReservationMade`) and time. Text: "Din booking på holdet den {start} er bekræftet." For a Ventelisteplads (`isFromWaitlist` true, #1298): "Du har fået en plads fra ventelisten på holdet den {start}. Kan du ikke komme, så afmeld dig, så pladsen går videre." The kind is the same; an event without the field gets the first text |
| Event (consumed) | `ReservationCancelled` | Queue `notification.reservation-cancelled`. One notification to the member, id `reservation-cancelled:<reservationId>` |
| Event (consumed) | `ClassSessionCancelled` | Queue `notification.class-session-cancelled`. One notification per listed member, id `class-session-cancelled:<classSessionId>:<memberId>`; none when the list is empty |
| Event (consumed) | `ClassSessionChanged` | Queue `notification.class-session-changed`. One notification per listed member, reserved (`memberIds`) or waitlisted (`waitlistedMemberIds`, optional, #1025), id `class-session-changed:<classSessionId>:<startTime as UTC>:<memberId>`; a waitlisted member is told they are still on the waitlist; none when both lists are empty |
| Event (consumed) | `MembershipPaused` | Queue `notification.membership-paused`. One notification to the member, id `membership-paused:<memberId>:<from>:<to>` |
| Event (consumed) | `MembershipCancelled` | Queue `notification.membership-cancelled`. One notification to the member, id `membership-cancelled:<memberId>:<cancelledAt as UTC>`; a member who joins again, or takes it back and cancels again in the same month (#1289), gets a new one |
| Event (consumed) | `MembershipCancellationWithdrawn` | Queue `notification.membership-cancellation-withdrawn`. One notification to the member, id `membership-cancellation-withdrawn:<memberId>:<withdrawnAt as UTC>`; taking it back again after a new cancellation in the same month gets a new one (#1291) |
| Event (consumed) | `PaymentFailed` | Queue `notification.payment-failed`. One notification to the member, id `payment-failed:<memberId>:<failedAt as UTC>` |
| Event (consumed) | `PaymentDeadlinePassed` | Queue `notification.payment-deadline-passed`. One notification to the member, id `payment-deadline-passed:<memberId>:<paymentMissingSince>` |
| Query | `GET /notifications?memberId={id}` (`GetDeliveryLogQueryHandler`) | The delivery log: a member's notifications, newest first. Træner and Admin only (docs/domain/ACCESS.md); a Træner gets only the Booking ones (`Notification.IsFromBooking`, #1278). Through the gateway at `/api/notification/notifications` |
| Command | `POST /notifications/from-trainer` (`CreateTrainerNotificationHandler`) | A personlig træner's own Notifikation (#1118), `{ memberId?, text }`: a text of 1 to 500 characters; one member, who must have a PT-forløb with the trainer (active or former), or no member for each active one. Training's `GET /training-programs` with the trainer's token says who the members are. One notification per member, id `trainer-notification:<send id>:<memberId>`, with `sentBy` the trainer's account id. 400 `TextMissing`, `TextTooLong`, `NotYourMember`, `NoActiveMembers`; 503 `TrainingUnavailable`. Træner and Admin |
| Query | `GET /notifications/mine` | The member's own notifications, newest first: the account in the token through Membership's `GET /members/by-account/{accountId}` (#1028). An account that isn't a member gets an empty list; Membership unavailable is 503 `MembershipUnavailable`. Medlem only. Through the gateway at `/api/notification/notifications/mine` |

## Talks to

| Other context / system | How | Pattern | Why |
|---|---|---|---|
| Booking | RabbitMQ events (`libs/FitLife.Messaging`) | Customer–Supplier | A reservation must not wait for a message to be sent |
| Membership | RabbitMQ events (`libs/FitLife.Messaging`) | Customer–Supplier | Same reason: a pause, a notice or a failed charge must not wait for a message to be sent |
| Membership | `GET /members/by-account/{accountId}` over REST (`Clients/MembershipClient`) | Open Host Service | The member behind a token's account, for `GET /notifications/mine` (#1028) |
| Training | `GET /training-programs` over REST with the trainer's token (`Clients/TrainingClient`) | Open Host Service | Who a personlig træner's members are, active or former, for their own Notifikation (#1118) |
| Identity | The token, checked with `libs/FitLife.Authentication` | Conformist | Every service checks the same token (CONTEXT-MAP section 4) |
| Messaging channels (SMS, e-mail, push) | Log only, in the PoC | ACL | External formats stay outside our model |

## Rules for this folder

- Other services are reached over HTTP or RabbitMQ events only, never by a `ProjectReference` (FITLIFE001). Events come in through `libs/FitLife.Messaging`, never RabbitMQ.Client directly.
- A text that names a class session's start writes it in Danish local time (`Europe/Copenhagen` through `TimeZoneInfo`, whatever offset the event carries; the image has `tzdata`, #1065). The notification ids keep the event's UTC time.
- MongoDB only in `NotificationService.Repositories` (TEAM001).
- `notifications` has the index `memberId_occurredAt` (`MemberId` ascending, `OccurredAt` descending), which serves the delivery log's filter and sort (#1192). It is created on the repository's first use, once per process, and tried again on the next use after a failed creation.
- `/health` stays mapped and open (`AllowAnonymous()`): every check, what `docker compose up --wait` and the readiness probe use. `/health/live` runs no dependency checks and serves the liveness probe, so a RabbitMQ outage doesn't restart the container (#303).
- Every other endpoint needs a token (`AddFitLifeAuthorization()`); the delivery log and `POST /notifications/from-trainer` need Træner or Admin, and `GET /notifications/mine` needs Medlem.
- The OpenAPI document and Scalar are mapped in Development only (course rule #7). `ApiDocumentationTests` checks it.
