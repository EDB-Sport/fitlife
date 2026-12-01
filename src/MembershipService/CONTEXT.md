# Membership (`src/MembershipService/`)

> From `docs/templates/CONTEXT.md`. Keep it under about 80 lines, and update it in the same PR that changes the model.

## Purpose

Membership, a supporting subdomain: who is a member of FitLife, and whether their membership gives access and the right to book (context map, section 3). It replaces the 2012 membership system's member register.

## Language in this context

| Term | Meaning here | In code |
|---|---|---|
| Medlem | A person who has joined FitLife. Keeps the id of the account that joined | `Member` |
| Medlemskab | The member's agreement: type, status and start date | `Membership` |
| Medlemstype | The kind of membership. The case has exactly one | `MembershipType` (`Standard`) |
| Medlemskabets tilstand | Where the membership is in its life, on a given day: Aktiv, Betaling mangler, Pause, Opsagt, Afsluttet | `MembershipStatus` (`Active`, `PaymentMissing`, `Paused`, `Cancelled`, `Ended`) |
| Betalingsudbyder | The external payment provider that charges the fee | `IPaymentProvider`, implemented by the ACL `PaymentProviderClient` |
| Indmeldelse | A person with an account joins with their token | `JoinMembershipCommand` |
| Pause | A period, both days included, in which the membership gives no access and no right to book (UC6) | `Membership.PausedFrom`, `PausedTo` |
| Opkrævning | The charge of one month's fee, on the first day of the month (UC18) | `MembershipCharge` (`Membership.LastCharge`) |
| Skyldig opkrævning | A declined charge that a cancelled membership still has to pay (#920) | `Membership.OwedFees` |

Words from other contexts that we do **not** use here: *user* or *login* (that is Identity's `Account`; we keep only its id), *subscription* (say `Membership`).

## Aggregates

| Root | Holds | Invariants |
|---|---|---|
| `Member` | The member id and the account id | An account id belongs to at most one member (the handler checks, and a unique index on `members.AccountId` catches a race) |
| `Membership` | Member id (by id only), type, stored status, start date, one pause period, the last training day, the owed fees | A new membership starts the day the member joins with `PaymentMissing`, which gives no access and no right to book, and becomes `Active` when the first fee is paid (`MarkPaid`). Stored before the charge and made active only after it, so an interrupted join never leaves an active, unpaid membership. A paid missing fee (`RegisterPayment`) makes `PaymentMissing` `Active` again (`RegisterPayment_WhenPaymentIsMissing_MakesTheMembershipActive`); a `Cancelled` one with owed fees owes one less and changes nothing else, also once `Ended` (`RegisterPayment_ForACancelledMembershipWithADeclinedCharge_IsPaidOnce`, `RegisterPayment_AfterTheLastTrainingDay_StillPaysTheDeclinedCharge`); a membership that owes no fee (`OwesFee`) doesn't change (`RegisterPayment_WhenNothingIsOwed_IsRejected`, `RegisterPayment_ForACancelledMembershipWithoutADeclinedCharge_IsNothingOwed`) |
| | | The status on a day (`StatusOn`, `IsActiveOn`) is computed from the dates, no background job: `Paused` from `PausedFrom` to `PausedTo` when the stored status is `Active` (`Pause_WhenActive_IsPausedOnlyInsideThePeriod`) |
| | | A monthly charge (`TryStartMonthlyCharge`, kept as `LastCharge`) is due on the first day of a month for a membership that is `Active` that day, or `Cancelled`, which is charged until its last training day, inside a pause period too, and not once `Ended` (#910, `TryStartMonthlyCharge_CancelledBeforeTheChargeDay_IsTrue`, `TryStartMonthlyCharge_CancelledDuringAPause_IsTrue`, `TryStartMonthlyCharge_AfterTheLastTrainingDay_IsFalse`); a paused or unpaid one isn't charged (`ChargeMonthlyFee_WhenNotActiveOnTheChargeDay_ChargesNothing`). Nor is one that started that day charged: it paid by joining (`ChargeMonthlyFee_ForAMembershipThatStartedThatDay_ChargesNothing`). At most once per month: the month is stored before the charge (`ChargeMonthlyFee_TwiceInTheSameMonth_ChargesOnce`, `ChargeMonthlyFee_StoresTheChargedMonthBeforeTheCharge`), so a run that stops during the charge doesn't charge that month again. A declined charge (`RegisterDeclinedCharge`) makes `Active` `PaymentMissing` (`ChargeMonthlyFee_WhenDeclined_MakesAnActiveMembershipPaymentMissing`) and leaves `Cancelled` cancelled, with the same last training day, owing that month's fee (`OwedFees`, one per declined charge: `RegisterDeclinedCharge_ForACancelledMembership_KeepsTheLastTrainingDayAndTheEnd`, `RegisterPayment_WithTwoDeclinedChargesInTheNoticePeriod_IsPaidTwice`), still publishing `PaymentFailed` (`ChargeMonthlyFee_WhenACancelledMembershipIsDeclined_StaysCancelledAndPublishesPaymentFailed`); a paid one changes no status (`ChargeMonthlyFee_WhenPaid_KeepsTheMembershipActive`) |
| | | `Pause(from, to, today)` is rejected, changing nothing, when the membership isn't `Active` today (`Pause_WhenNotActive_IsRejected`, `Pause_WhilePaused_IsRejected`), when `from` is before today (`Pause_StartingBeforeToday_IsRejected`) or when `to` isn't after `from` (`Pause_EndingOnOrBeforeItsStart_IsRejected`). One pause period: a new one replaces one still to come |
| | | `EndPause(today)` removes a pause period that isn't over, so the membership is `Active` from today (`EndPause_WhilePaused_MakesTheMembershipActiveFromToday`, `EndPause_BeforeThePauseStarts_RemovesIt`); otherwise `NoPauseToEnd` (`EndPause_WithNoPause_IsRejected`) |
| | | `Cancel(today)` (UC8): one month's notice from the first day of the coming month, so `LastTrainingDay` is the last day of the month after today's (`Cancel_OnADay_SetsTheLastTrainingDayToTheEndOfTheNextMonth`). Aktiv, Pause and Betaling mangler can be cancelled (`Cancel_WhilePaused_IsCancelled`); the stored status becomes `Cancelled`, which isn't Aktiv (`IsActive_AfterCancelling_IsFalse`). The missing fee of `PaymentMissing` is still owed (`RegisterPayment_AfterCancellingWithPaymentMissing_IsPaidOnce`). Opsagt keeps the right to book until the membership ends (`MayBookOn`, #913: `MayBookOn_AfterCancelling_UntilAndOnTheLastTrainingDay_IsTrue`, `MayBookOn_TheDayAfterTheLastTrainingDay_IsFalse`), but not while it owes a fee (`OwedFees`, so not after cancelling with Betaling mangler until it is paid: `MayBookOn_AfterCancellingWithPaymentMissing_IsFalseUntilPaid`, nor after a declined charge: `MayBookOn_AfterADeclinedChargeWhileCancelled_IsFalse`) and not inside its pause period (`MayBookOn_AfterPausingThenCancelling_IsFalseInsideThePause`). The API's `isActive` is `MayBookOn` today. `Cancelled` up to and including the last training day, inside a pause period too, `Ended` from the day after (`StatusOn_OnTheLastTrainingDay_IsCancelled`, `StatusOn_TheDayAfterTheLastTrainingDay_IsEnded`). Rejected with `MembershipAlreadyCancelled`, the last training day unchanged, when the status today is `Cancelled` or `Ended` (`Cancel_WhenAlreadyCancelled_IsRejected`, `Cancel_AfterTheLastTrainingDay_IsRejected`) |
| | | Betalingsfrist overskredet (#863): `PaymentMissingSince` is the day the membership became `PaymentMissing` (on joining and on a declined charge) and is cleared when it becomes `Active`. `PaymentDeadlinePassed(day)` is true from 7 days after it (`PaymentDeadlinePassed_OnDaySix_IsFalse`, `PaymentDeadlinePassed_OnDaySeven_IsTrue`); `CheckPaymentDeadline(today)` records once that it was announced (`PaymentDeadlineAnnounced`, `CheckPaymentDeadline_OnDaySevenTwice_AnnouncesOnce`). A `PaymentMissing` stored before #863 has no day: the first check records today, so nobody is announced at once. Only `PaymentMissing` has a deadline: a declined charge on a `Cancelled` membership sets no `PaymentMissingSince`, as it ends on its last training day anyway (#920, `RegisterDeclinedCharge_ForACancelledMembership_StartsNoPaymentDeadline`) |

## Commands, queries and events

| Kind | Name | Notes |
|---|---|---|
| Command | `JoinMembershipCommand` | `POST /members`. The account id comes from the token (`sub`), never from the body. With `PaymentProvider:ForwardMockResponseName` true (compose only), the request's `x-mock-response-name` goes on to the payment mock, so the local stack can get a declined first fee (#901); otherwise `PaymentProvider:MockResponseName` is sent when set (Azure: `charge-approved`, #762). 409 `AccountIsAlreadyAMember` when the account is already a member (#542). Then the first fee (`Membership:MonthlyFeeDkk`) is charged; paid → `Active`, otherwise it stays `PaymentMissing` |
| Command | `PayMembershipCommand` | `POST /members/me/payment`, no body: the account in the token pays one missing fee (UC18). 409 `code` `NothingIsOwed` unless a fee is owed (`OwesFee`: `PaymentMissing`, or `Cancelled` with owed fees), and then nothing is charged. Accepted → the membership is read again and the payment registered (`HandleAsync_WhenTheMemberCancelsDuringTheCharge_KeepsTheCancellation`): `PaymentMissing` becomes `Active`, `Cancelled` stays; 200 with the body of `GET /members/me`; not accepted → nothing saved, 409 `code` `ChargeDeclined`. 404 when the account hasn't joined |
| Job | `Jobs/MonthlyChargeJob` | Runs `Application/ChargeMonthlyFeeHandler` at start and then once an hour, when `MonthlyCharge:Enabled` is true (compose sets it, and Azure when the deploy has the payment mock's address; off in `appsettings.json`). The handler charges what is due on the UTC date from `TimeProvider`, one member at a time, and does nothing on any other day than the first. A service that is down the whole first day charges nobody that month |
| Job | `Jobs/PaymentDeadlineJob` | Runs `Application/AnnouncePaymentDeadlinesHandler` at start and then once an hour, when `PaymentDeadline:Enabled` is true (compose and Azure set it; off in `appsettings.json`). For each membership whose deadline passed on today's UTC date it saves that it was announced, then publishes `PaymentDeadlinePassed` (#863) |
| Command | `PauseMembershipCommand` | `PUT /members/me/pause` `{ "from": "2026-12-01", "to": "2026-12-31" }`: 200 with the body of `GET /members/me` (`MyMembershipResponse`, #675), which names the new pause period, or 409 problem details whose `code` is the `PauseResult` name. A missing or malformed date is 400 |
| Command | `EndPauseCommand` | `DELETE /members/me/pause`: 200 with the same body, with `pausedFrom` and `pausedTo` null, or 409 with `"code": "NoPauseToEnd"`. Both commands: 404 when the account hasn't joined; "today" is the UTC date from `TimeProvider` |
| Command | `CancelMembershipCommand` | `POST /members/me/cancellation`, no body (UC8): 200 `{ "lastTrainingDay": "2026-12-31" }`, or 409 with `"code": "MembershipAlreadyCancelled"`. 404 when the account hasn't joined; "today" is the UTC date from `TimeProvider` |
| Query | by account id | `GET /members/by-account/{accountId}`: the `MemberId`, whether the membership is active today (`Paused` inside a pause period), and `pausedFrom` and `pausedTo` while a pause period is running or still to come (`HasPauseNotOverOn`), else both null (#536), 404 for an unknown account. For a Medlem only the account in the token: another account answers 404 too, so a member can't look up other members. Træner and Admin look up any account: the portal's notification log maps the chosen account to its member id (#894). Booking asks this before a reservation (#173) |
| Query | my membership | `GET /members/me`: the membership of the account in the token (`sub`, never the path): `memberId`, `membershipType`, `membershipStatus`, `isActive`, `startDate`, and `pausedFrom` and `pausedTo` while a pause period is running or still to come (`HasPauseNotOverOn`), else both null (#637, #676), as in `GET /members/by-account/{accountId}`, `lastTrainingDay` (null unless cancelled), and `owesFee`, whether the payment command would charge (#920). 404 when the account hasn't joined. The member portal's "Mit medlemskab" reads it (#210) |
| Event published | `MembershipPaused` (`contracts/events/membership-paused.schema.json`) | After a pause is saved: `memberId`, `from`, `to` (#251). Not for a rejected pause or a pause ended early |
| Event published | `PaymentFailed` (`contracts/events/payment-failed.schema.json`) | After a join is saved with `PaymentMissing` because the first charge didn't go through: `memberId`, `failedAt` (#251). Also after a declined monthly charge is saved (#753). Not for a declined `POST /members/me/payment`, which saves nothing |
| Event published | `MembershipCancelled` (`contracts/events/membership-cancelled.schema.json`) | After a cancellation is saved: `memberId`, `lastTrainingDay` (#649). Not when the membership is already cancelled or the account hasn't joined |
| Event published | `PaymentDeadlinePassed` (`contracts/events/payment-deadline-passed.schema.json`) | After a passed payment deadline is saved as announced: `memberId`, `paymentMissingSince`, `passedAt` (#863). Once per missing payment; the membership is kept and stays `PaymentMissing` |

All four are published after the save, through `Application/MembershipEventPublisher` and `libs/FitLife.Messaging`, without the request's token. A failed publish is logged and the change is kept, so the member's answer is the same; there is no outbox, so that event is lost (#192's safe default).

## Talks to

| Other context / system | How | Pattern | Why |
|---|---|---|---|
| Identity | The JWT, checked with `libs/FitLife.Authentication` | Open Host Service (upstream) | Every service checks the same token the same way |
| Booking; Access (NEXT) | REST, the lookup by account id | Open Host Service (we are upstream) | Several contexts need the same answer, synchronously |
| Booking, Notification | RabbitMQ events (`MembershipPaused`, `MembershipCancelled`, `PaymentFailed`, `PaymentDeadlinePassed`) on `fitlife.events` | Customer-Supplier (we are upstream) | Booking frees a paused member's seats (#243); Notification tells the member (#224) |
| Payment provider | REST, `POST /v1/charges` at `PaymentProvider:BaseUrl`; a Postman Mock Server in the PoC (`tests/postman/mocks/payment-provider.*`) | ACL: `PaymentProvider/PaymentProviderClient` is the only class that knows its field names | External system (P5). Declined, a provider error and no answer all mean the fee is not paid. Once a charge starts, a cancelled request stops neither the charge nor the save of its result, so a paid fee is never left as `PaymentMissing`; the client's 10 s time-out still applies (#544) |

## Not in the PoC

Two rules of TO-BE-kontekst section 8 are not built: the model has five states and one membership type, and no age or guardian.

| Rule | Why it is left out | What would add it |
|---|---|---|
| **Afventer samtykke**: a member under 18 waits for a parent's approval before the membership is `Aktiv` | No age or guardian in the model, and a real proof of who the parent is needs MitID, which TO-BE-kontekst section 10 leaves out of the PoC | A first state, ahead of `PaymentMissing`, that a guardian's approval ends; it needs the member's age and guardian |
| **Binding**: an agreement can bind a member for a period, which limits downgrading, never cancelling after it | One membership type (`GLOSSARY.md`, Medlemstype), so there is nothing to downgrade to | A property of `Membership`, checked when a type is changed; it comes with a second type |

## Rules for this folder

- Every endpoint needs a valid token. The password never passes through Membership.
- MongoDB types only in `MembershipService.Repositories` (TEAM001). The domain is stored through document classes there, so `*.Domain` has no MongoDB attributes and no public setters.
- Database `membership`, user `membership-svc`. The password is `MongoDb:Password` from Vault.
- `/health` stays mapped. The OpenAPI document and Scalar are mapped in Development only (course rule #7).
