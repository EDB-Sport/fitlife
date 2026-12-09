namespace MemberPortal.Web;

/// <summary>
/// The Danish sentences the portal shows when a service says no, and when a page's component throws (#773). A page
/// shows a sentence, never the service's own text, status code or <c>code</c>. #207 to #210 add their rows.
/// </summary>
public static class ErrorSentences
{
    /// <summary>Shown for any answer the page has no sentence for, and for no answer at all.</summary>
    public const string Generic = "Det lykkedes ikke. Prøv igen om lidt.";

    /// <summary>Shown in place of the page when one of its components throws (#773).</summary>
    public const string PageFailed = "Der skete en fejl. Prøv igen om lidt.";

    /// <summary>Identity's <c>EmailAlreadyTaken</c>. The page adds a link to the log-in page.</summary>
    public const string EmailAlreadyTaken = "Der findes allerede en konto med den e-mail. Log ind i stedet.";

    /// <summary>Identity's 400 on a new account.</summary>
    public const string InvalidNewAccount = "Skriv en gyldig e-mail og en adgangskode på mindst 8 tegn.";

    /// <summary>The account is made and the person logged in, but joining failed.</summary>
    public const string AccountMadeButNotJoined = "Din konto er oprettet, men vi kunne ikke melde dig ind. Prøv igen.";

    /// <summary>Membership's 409 on joining: the account is already a member.</summary>
    public const string AlreadyAMember = "Du er allerede medlem.";

    /// <summary>Membership's 409 <c>EndedMembershipOwesFee</c> on joining again: the ended membership still owes a fee (#1309).</summary>
    public const string EndedMembershipOwesFee = "Dit tidligere medlemskab skylder stadig betaling. Betal på Mit medlemskab, før du melder dig ind igen.";

    /// <summary>Membership's 201 with <c>PaymentMissing</c>: the person is a member, but the first fee isn't paid (#546).</summary>
    public const string JoinedButPaymentMissing = "Du er meldt ind, men betalingen mangler. Du kan ikke tilmelde dig, før den er betalt.";

    /// <summary>Booking's <c>ClassSessionFull</c> (#207).</summary>
    public const string ClassSessionFull = "Holdet er fuldt. Du kan skrive dig på ventelisten.";

    /// <summary>Booking's <c>MemberAlreadyHasReservation</c> (#207).</summary>
    public const string MemberAlreadyHasReservation = "Du har allerede en plads på holdet.";

    /// <summary>Booking's and Membership's <c>MembershipNotActive</c>: only an active membership may book (#207) or be paused (#211).</summary>
    public const string MembershipNotActive = "Dit medlemskab er ikke aktivt.";

    /// <summary>Booking's <c>MembershipUnavailable</c>: Booking couldn't ask Membership (#207).</summary>
    public const string MembershipUnavailable = "Vi kan ikke tjekke dit medlemskab lige nu. Prøv igen om lidt.";

    /// <summary>Booking's <c>ClassSessionNotFound</c>, or its 404 without a code (#207).</summary>
    public const string ClassSessionNotFound = "Holdet findes ikke længere.";

    /// <summary>Booking's <c>ClassSessionStarted</c>: the class session has started (#540).</summary>
    public const string ClassSessionStarted = "Holdet er startet.";

    /// <summary>Booking's <c>TooFarAhead</c>: a reservation opens 4 weeks before the start (#540).</summary>
    public const string TooFarAhead = "Du kan tidligst tilmelde dig 4 uger før holdet starter.";

    /// <summary>Booking's <c>ClassSessionCancelled</c> (#540).</summary>
    public const string ClassSessionCancelled = "Holdet er aflyst.";

    /// <summary>Booking's <c>WaitlistClosed</c>: the waitlist closes 2 hours before the start (#540).</summary>
    public const string WaitlistClosed = "Ventelisten lukker 2 timer før start.";

    /// <summary>Booking's <c>ClassSessionNotFull</c>: there is a free seat, so there is no waitlist to join (#540).</summary>
    public const string ClassSessionNotFull = "Der er en ledig plads. Tilmeld dig den i stedet.";

    /// <summary>Booking's <c>MemberAlreadyOnWaitlist</c> (#540).</summary>
    public const string MemberAlreadyOnWaitlist = "Du står allerede på ventelisten.";

    /// <summary>Booking's <c>NoWaitlist</c>: personal training has one seat and no waitlist (#1144).</summary>
    public const string NoWaitlist = "Personlig træning har ingen venteliste.";

    /// <summary>Booking's <c>CapacityOverLimit</c>: a class session has at most 200 seats (#1206).</summary>
    public const string CapacityOverLimit = "Der kan højst være 200 pladser på et hold.";

    /// <summary>Booking's <c>DurationOverLimit</c>: a class session lasts at most 240 minutes (#1206).</summary>
    public const string DurationOverLimit = "Et hold kan højst vare 240 minutter.";

    /// <summary>Booking's <c>StartTooFarAhead</c>: a class session starts at most a year ahead (#1206).</summary>
    public const string StartTooFarAhead = "Starttiden kan højst være et år frem.";

    /// <summary>Booking's <c>InstructorNameTooLong</c>: an instructor's name is at most 100 characters (#1206).</summary>
    public const string InstructorNameTooLong = "Instruktørens navn kan højst være 100 tegn.";

    /// <summary>Booking's <c>ConcurrentChange</c>: the save lost to another request on the same class session (#540).</summary>
    public const string ConcurrentChange = "Holdet blev ændret imens. Prøv igen.";

    /// <summary>Membership's <c>ConcurrentChange</c>: the save lost to another request on the same membership (#945, #1095).</summary>
    public const string MembershipConcurrentChange = "Dit medlemskab blev ændret imens. Prøv igen.";

    /// <summary>Membership's <c>ChargeDeclined</c>: the payment provider did not accept the charge (#535).</summary>
    public const string ChargeDeclined = "Betalingen blev afvist. Prøv igen senere.";

    /// <summary>Membership's <c>NothingIsOwed</c>: the membership owes no fee (#535).</summary>
    public const string NothingIsOwed = "Du skylder ikke noget.";

    /// <summary>Membership's <c>PaymentInProgress</c>: another payment of the fee is still being charged (#946).</summary>
    public const string PaymentInProgress = "Din betaling er allerede i gang. Vent et øjeblik, og se så om den er gået igennem.";

    /// <summary>Membership's <c>PauseStartsInThePast</c> (#211).</summary>
    public const string PauseStartsInThePast = "Pausen kan ikke starte før i dag.";

    /// <summary>Membership's <c>PauseEndsBeforeItStarts</c> (#211).</summary>
    public const string PauseEndsBeforeItStarts = "Pausen skal slutte efter den dag, den starter.";

    /// <summary>Membership's <c>PauseStartsThisMonth</c> (#1108).</summary>
    public const string PauseStartsThisMonth = "Pausen kan tidligst starte den 1. i næste måned.";

    /// <summary>Membership's <c>PauseStartsInsideAMonth</c> (#1108).</summary>
    public const string PauseStartsInsideAMonth = "Pausen skal starte den 1. i en måned.";

    /// <summary>Membership's <c>PauseEndsInsideAMonth</c> (#1108).</summary>
    public const string PauseEndsInsideAMonth = "Pausen skal slutte den sidste dag i en måned.";

    /// <summary>Membership's <c>PauseTooLong</c>: a pause covers at most 3 whole months in a row (#1275).</summary>
    public const string PauseTooLong = "Pausen kan højst vare 3 måneder.";

    /// <summary>Membership's <c>NoPauseToEnd</c> (#211).</summary>
    public const string NoPauseToEnd = "Du har ingen pause at afslutte.";

    /// <summary>Membership's <c>MembershipAlreadyCancelled</c>: the membership is already cancelled (#210).</summary>
    public const string MembershipAlreadyCancelled = "Dit medlemskab er allerede opsagt.";

    /// <summary>Membership's <c>StaffMembershipKept</c>: staff keep their membership while they hold the role (#1140).</summary>
    public const string StaffMembershipKept = "Som personale beholder du dit medlemskab, så det kan ikke opsiges.";

    /// <summary>Membership's <c>NoCancellationToWithdraw</c>: the membership isn't cancelled, so there is nothing to take back (#1289).</summary>
    public const string NoCancellationToWithdraw = "Dit medlemskab er ikke opsagt, så der er ingen opsigelse at trække tilbage.";

    /// <summary>Membership's <c>LastTrainingDayPassed</c>: the last training day has passed and the membership has ended (#1289).</summary>
    public const string LastTrainingDayPassed = "Din sidste træningsdag er passeret, så opsigelsen kan ikke trækkes tilbage.";

    /// <summary>Identity's 409 on taking the role Træner: it is the account's only role (#741).</summary>
    public const string TraenerIsTheOnlyRole = "Træner er kontoens eneste rolle, og en konto har altid mindst én rolle.";

    /// <summary>
    /// The sentence for a problem-details <c>code</c> of Booking (or of Identity), never its text. The codes are compared exactly, as the
    /// services send them. A page that shows Membership's answer uses <see cref="ForMembershipCode"/>: both services answer
    /// <c>ConcurrentChange</c>, and each has its own sentence (#1095).
    /// </summary>
    /// <param name="code">The <c>code</c>, or <see langword="null"/> when the answer had none.</param>
    /// <returns>The code's sentence, or <see cref="Generic"/> for any code the portal has no sentence for.</returns>
    public static string ForCode(string? code)
    {
        return code switch
        {
            "ClassSessionFull" => ClassSessionFull,
            "MemberAlreadyHasReservation" => MemberAlreadyHasReservation,
            "MembershipNotActive" => MembershipNotActive,
            "AccountIsAlreadyAMember" => AlreadyAMember,
            "EndedMembershipOwesFee" => EndedMembershipOwesFee,
            "MembershipUnavailable" => MembershipUnavailable,
            "ClassSessionNotFound" => ClassSessionNotFound,
            "ClassSessionStarted" => ClassSessionStarted,
            "TooFarAhead" => TooFarAhead,
            "ClassSessionCancelled" => ClassSessionCancelled,
            "WaitlistClosed" => WaitlistClosed,
            "ClassSessionNotFull" => ClassSessionNotFull,
            "MemberAlreadyOnWaitlist" => MemberAlreadyOnWaitlist,
            "NoWaitlist" => NoWaitlist,
            "CapacityOverLimit" => CapacityOverLimit,
            "DurationOverLimit" => DurationOverLimit,
            "StartTooFarAhead" => StartTooFarAhead,
            "InstructorNameTooLong" => InstructorNameTooLong,
            "ConcurrentChange" => ConcurrentChange,
            "ChargeDeclined" => ChargeDeclined,
            "NothingIsOwed" => NothingIsOwed,
            "PaymentInProgress" => PaymentInProgress,
            "PauseStartsInThePast" => PauseStartsInThePast,
            "PauseEndsBeforeItStarts" => PauseEndsBeforeItStarts,
            "PauseStartsThisMonth" => PauseStartsThisMonth,
            "PauseStartsInsideAMonth" => PauseStartsInsideAMonth,
            "PauseEndsInsideAMonth" => PauseEndsInsideAMonth,
            "PauseTooLong" => PauseTooLong,
            "NoPauseToEnd" => NoPauseToEnd,
            "MembershipAlreadyCancelled" => MembershipAlreadyCancelled,
            "StaffMembershipKept" => StaffMembershipKept,
            "NoCancellationToWithdraw" => NoCancellationToWithdraw,
            "LastTrainingDayPassed" => LastTrainingDayPassed,
            _ => Generic,
        };
    }

    /// <summary>The sentence for a problem-details <c>code</c> of Membership, never its text: <see cref="ForCode"/>, except that its <c>ConcurrentChange</c> is about the membership (#1095).</summary>
    /// <param name="code">The <c>code</c>, or <see langword="null"/> when the answer had none.</param>
    /// <returns>The code's sentence, or <see cref="Generic"/> for any code the portal has no sentence for.</returns>
    public static string ForMembershipCode(string? code)
    {
        if (string.Equals(code, "ConcurrentChange", StringComparison.Ordinal))
        {
            return MembershipConcurrentChange;
        }

        return ForCode(code);
    }
}
