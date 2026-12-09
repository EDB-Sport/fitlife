using System.Globalization;

namespace MemberPortal.Web.Components.Pages.Staff;

/// <summary>
/// The Danish sentences of the staff page <c>/personale/hold</c> (Personale, #739). The page shows a sentence, never Booking's
/// text, status code or <c>code</c>.
/// </summary>
public static class StaffTexts
{
    /// <summary>The page's heading and the schedule form's button.</summary>
    public const string Heading = "Planlæg hold";

    /// <summary>Shown when the class schedule can't be read.</summary>
    public const string Unavailable = "Vi kan ikke hente holdene lige nu. Prøv igen om lidt.";

    /// <summary>Shown when there is no upcoming class session.</summary>
    public const string NoClassSessions = "Der er ingen kommende hold.";

    /// <summary>Booking's 201 on scheduling.</summary>
    public const string Scheduled = "Holdet er planlagt.";

    /// <summary>Booking's 400 or 404 on scheduling, which carry no code.</summary>
    public const string ScheduleRejected = "Holdet kunne ikke planlægges. Starttiden skal være efter nu, og varighed og pladser skal være mindst 1.";

    /// <summary>Booking's 204 on moving the start.</summary>
    public const string Moved = "Holdets starttid er flyttet.";

    /// <summary>Booking's 204 on changing the capacity (#1029).</summary>
    public const string CapacityChanged = "Holdets pladser er ændret.";

    /// <summary>Booking's <c>CapacityUnderOne</c>, and a "Ret pladser" form posted without a number.</summary>
    public const string CapacityUnderOne = "Pladser skal være mindst 1.";

    /// <summary>Booking's <c>CapacityUnderReservations</c>: fewer seats than reservations.</summary>
    public const string CapacityUnderReservations = "Der er flere tilmeldinger end pladser. Vælg mindst lige så mange pladser, som der er tilmeldinger.";

    /// <summary>Booking's 204 on cancelling.</summary>
    public const string Cancelled = "Holdet er aflyst.";

    /// <summary>Shown in the list for a cancelled class session (Hold aflyst).</summary>
    public const string CancelledText = "Aflyst";

    /// <summary>Booking's <c>ClassSessionAlreadyCancelled</c> and <c>ClassSessionCancelled</c>.</summary>
    public const string AlreadyCancelled = "Holdet er allerede aflyst.";

    /// <summary>Booking's <c>ClassSessionStarted</c>.</summary>
    public const string Started = "Holdet er gået i gang og kan ikke ændres.";

    /// <summary>Booking's <c>ClassSessionNotFound</c>.</summary>
    public const string NotFound = "Holdet findes ikke længere.";

    /// <summary>Booking's <c>StartNotInTheFuture</c> on moving.</summary>
    public const string StartNotInTheFuture = "Den nye starttid skal være efter nu.";

    /// <summary>Booking's <c>ConcurrentChange</c>: another request changed the class session at the same time (#245).</summary>
    public const string ConcurrentChange = "Holdet blev ændret samtidig. Prøv igen.";

    /// <summary>Booking's <c>InstructorBusy</c>: the instructor's account leads another class session at that time (#1143).</summary>
    public const string InstructorBusy = "Instruktøren har et andet hold på det tidspunkt.";

    /// <summary>Booking's <c>NotYourClassSession</c>: another Træner leads the class session (#1143).</summary>
    public const string NotYourClassSession = "Holdet er en anden træners. Du kan kun ændre dine egne hold.";

    /// <summary>Booking's <c>PersonalTrainingShape</c>: personal training with another length or more seats (#1144).</summary>
    public const string PersonalTrainingShape = "Personlig træning varer 30 minutter og har 1 plads.";

    /// <summary>The sentence for Booking's <c>code</c> on scheduling, whose 400 and 404 carry none.</summary>
    /// <param name="code">The <c>code</c>, or <see langword="null"/> when the answer had none.</param>
    /// <returns>The code's sentence, or <see cref="ScheduleRejected"/>.</returns>
    public static string ForScheduleCode(string? code)
    {
        return code switch
        {
            "InstructorBusy" => InstructorBusy,
            "PersonalTrainingShape" => PersonalTrainingShape,
            "CapacityOverLimit" => ErrorSentences.CapacityOverLimit,
            "DurationOverLimit" => ErrorSentences.DurationOverLimit,
            "StartTooFarAhead" => ErrorSentences.StartTooFarAhead,
            "InstructorNameTooLong" => ErrorSentences.InstructorNameTooLong,
            _ => ScheduleRejected,
        };
    }

    /// <summary>The sentence for Booking's <c>code</c> on moving, changing the capacity or cancelling, never its text.</summary>
    /// <param name="code">The <c>code</c>, or <see langword="null"/> when the answer had none.</param>
    /// <returns>The code's sentence, or <see cref="ErrorSentences.Generic"/> for a code the page has no sentence for.</returns>
    public static string ForCode(string? code)
    {
        return code switch
        {
            "ClassSessionAlreadyCancelled" or "ClassSessionCancelled" => AlreadyCancelled,
            "ClassSessionStarted" => Started,
            "ClassSessionNotFound" => NotFound,
            "StartNotInTheFuture" => StartNotInTheFuture,
            "CapacityUnderOne" => CapacityUnderOne,
            "CapacityUnderReservations" => CapacityUnderReservations,
            "CapacityOverLimit" => ErrorSentences.CapacityOverLimit,
            "StartTooFarAhead" => ErrorSentences.StartTooFarAhead,
            "ConcurrentChange" => ConcurrentChange,
            "InstructorBusy" => InstructorBusy,
            "NotYourClassSession" => NotYourClassSession,
            "PersonalTrainingShape" => PersonalTrainingShape,
            _ => ErrorSentences.Generic,
        };
    }

    /// <summary>Opens the list of who is on a class session (#1024).</summary>
    public const string ShowParticipants = "Vis tilmeldinger";

    /// <summary>Closes the list of who is on a class session.</summary>
    public const string HideParticipants = "Skjul tilmeldinger";

    /// <summary>The heading over the members with a reservation.</summary>
    public const string ReservationsHeading = "Tilmeldinger";

    /// <summary>The heading over the waitlist.</summary>
    public const string WaitlistHeading = "Venteliste";

    /// <summary>Shown when nobody has a reservation.</summary>
    public const string NoReservations = "Ingen er tilmeldt endnu.";

    /// <summary>Shown for a member who joined before names were kept.</summary>
    public const string MemberWithoutName = "Medlem uden navn";

    /// <summary>Shown when Booking or Membership can't be read for the list.</summary>
    public const string ParticipantsUnavailable = "Vi kan ikke hente tilmeldingerne lige nu. Prøv igen om lidt.";

    /// <summary>The schedule form's list of Træner accounts, only for an Admin (#1143).</summary>
    public const string InstructorAccountLabel = "Trænerens konto";

    /// <summary>The empty first choice in the list of Træner accounts.</summary>
    public const string NoAccount = "Ingen konto";

    /// <summary>The heading of <c>/personale/mine-tider</c> (#1143).</summary>
    public const string MyTimesHeading = "Mine tider";

    /// <summary>Shown when the Træner leads no upcoming class session.</summary>
    public const string NoOwnClassSessions = "Du har ingen kommende hold.";

    /// <summary>Shown over the times when Membership can't be read for the names.</summary>
    public const string NamesUnavailable = "Vi kan ikke hente navnene lige nu. Prøv igen om lidt.";

    /// <summary>The heading of the form that opens times for personal training (#1144).</summary>
    public const string OpenTimesHeading = "Åbn tider til personlig træning";

    /// <summary>Says under the heading what the form does.</summary>
    public const string OpenTimesHelp = "Vælg en dag og et tidsrum. Der bliver åbnet én tid pr. 30 minutter.";

    /// <summary>The form's button.</summary>
    public const string OpenTimes = "Åbn tider";

    /// <summary>Shown when the class schedule can't be read for the centres.</summary>
    public const string CentersUnavailable = "Vi kan ikke hente centrene lige nu. Prøv igen om lidt.";

    /// <summary>The form posted with less than one whole time between from and to.</summary>
    public const string AtLeastHalfAnHour = "Vælg et tidsrum på mindst 30 minutter.";

    /// <summary>Booking's 400 on opening a time, which carries no code.</summary>
    public const string OpenRejected = "Tiderne kunne ikke åbnes. De skal ligge efter nu.";

    /// <summary>The chip on a time nobody has booked.</summary>
    public const string FreeTime = "Ledig";

    /// <summary>The chip on a time a member has booked.</summary>
    public const string BookedTime = "Tilmeldt";

    /// <summary>The button that removes a free time.</summary>
    public const string RemoveTime = "Fjern";

    /// <summary>Booking's 204 on removing a time.</summary>
    public const string TimeRemoved = "Tiden er fjernet.";

    /// <summary>Stands in for Booking's <c>code</c> when Booking gave no answer. Never shown.</summary>
    internal const string UnavailableCode = "Unavailable";

    /// <summary>The heading of <c>/personale/kalender</c> (#1110).</summary>
    public const string CalendarHeading = "Min kalender";

    /// <summary>Shown when the Træner has no upcoming ledig tid.</summary>
    public const string NoAvailableTimes = "Du har ingen ledige tider endnu.";

    /// <summary>Shown when Training can't be read for the calendar.</summary>
    public const string CalendarUnavailable = "Vi kan ikke hente din kalender lige nu. Prøv igen om lidt.";

    /// <summary>The heading of the form that adds a ledig tid.</summary>
    public const string AddAvailableTimeHeading = "Læg en ledig tid i kalenderen";

    /// <summary>The form's button.</summary>
    public const string AddAvailableTime = "Læg i kalenderen";

    /// <summary>Training's 201 on adding a ledig tid.</summary>
    public const string AvailableTimeAdded = "Tiden er lagt i kalenderen.";

    /// <summary>The row text a screen reader reads after "Fjern", and the chip on a ledig tid nobody has picked.</summary>
    public const string AvailableTimeRow = "Ledig tid";

    /// <summary>The chip on a ledig tid a member has picked.</summary>
    public const string PickedTime = "Valgt";

    /// <summary>Training's <c>StartNotInTheFuture</c>.</summary>
    public const string AvailableTimeNotInTheFuture = "Tiden skal ligge efter nu.";

    /// <summary>Training's <c>DurationOverLimit</c> and <c>DurationUnderOneMinute</c>, and the form's own check.</summary>
    public const string AvailableTimeLength = "Længden skal være fra 1 til 240 minutter.";

    /// <summary>Training's <c>OverlapsAnotherTime</c>.</summary>
    public const string AvailableTimeOverlaps = "Du har allerede en tid, der overlapper. Vælg et andet tidspunkt.";

    /// <summary>Training's <c>ConcurrentChange</c>.</summary>
    public const string CalendarConcurrentChange = "Kalenderen blev ændret samtidig. Prøv igen.";

    /// <summary>Training's <c>TimePicked</c>: a member has picked the time since the page was shown.</summary>
    public const string AvailableTimePicked = "En medlem har valgt tiden, så den kan ikke fjernes.";

    /// <summary>Training's <c>TimeNotFound</c>.</summary>
    public const string AvailableTimeNotFound = "Tiden findes ikke længere.";

    /// <summary>The sentence for Training's <c>code</c> on adding or removing a ledig tid, never its text.</summary>
    /// <param name="code">The <c>code</c>, or empty when the answer had none.</param>
    /// <returns>The code's sentence, or <see cref="ErrorSentences.Generic"/> for a code the portal has no sentence for.</returns>
    public static string ForCalendarCode(string code)
    {
        return code switch
        {
            "StartNotInTheFuture" => AvailableTimeNotInTheFuture,
            "DurationUnderOneMinute" or "DurationOverLimit" => AvailableTimeLength,
            "OverlapsAnotherTime" => AvailableTimeOverlaps,
            "ConcurrentChange" => CalendarConcurrentChange,
            "TimePicked" => AvailableTimePicked,
            "TimeNotFound" => AvailableTimeNotFound,
            _ => ErrorSentences.Generic,
        };
    }

    /// <summary>The sentence for Booking's <c>code</c> on opening a time.</summary>
    /// <param name="code">The <c>code</c>, empty when the answer had none, or <see cref="UnavailableCode"/>.</param>
    /// <returns>The code's sentence, or <see cref="OpenRejected"/> for an answer without a code.</returns>
    public static string ForOpenCode(string code)
    {
        if (code.Length == 0)
        {
            return OpenRejected;
        }

        return ForCode(code);
    }

    /// <summary>How many times were opened, and how many were skipped because the Træner was busy.</summary>
    /// <param name="opened">How many were opened.</param>
    /// <param name="skipped">How many were skipped.</param>
    /// <returns>The sentence.</returns>
    public static string Opened(int opened, int skipped)
    {
        string unit = "tider";
        if (opened == 1)
        {
            unit = "tid";
        }

        string sentence = string.Create(CultureInfo.InvariantCulture, $"{opened} {unit} er åbnet.");
        if (skipped == 0)
        {
            return sentence;
        }

        return sentence + string.Create(CultureInfo.InvariantCulture, $" {skipped} blev sprunget over, fordi du allerede har noget på det tidspunkt.");
    }

    /// <summary>The notification log's list of members (#894), by e-mail address.</summary>
    public const string MemberLabel = "Medlem";

    /// <summary>The notification log's empty first choice in the list of members.</summary>
    public const string ChooseMember = "Vælg et medlem";

    /// <summary>The notification log's form posted without a member.</summary>
    public const string MemberRequired = "Vælg et medlem.";

    /// <summary>Membership's 404 for the chosen account: it hasn't joined.</summary>
    public const string NotAMember = "Kontoen er ikke medlem, så den har ingen notifikationer.";

    /// <summary>The heading of <c>/personale/pt-forloeb</c> (#1331).</summary>
    public const string TrainingProgramsHeading = "PT-forløb";

    /// <summary>Shown when the Træner has started no PT-forløb.</summary>
    public const string NoTrainingPrograms = "Du har ikke startet noget PT-forløb endnu.";

    /// <summary>Shown when Training can't list the PT-forløb.</summary>
    public const string TrainingProgramsUnavailable = "Vi kan ikke hente dine PT-forløb lige nu. Prøv igen om lidt.";

    /// <summary>The heading of the form that starts a PT-forløb.</summary>
    public const string StartTrainingProgramHeading = "Start et PT-forløb";

    /// <summary>The button that starts a PT-forløb.</summary>
    public const string StartTrainingProgram = "Start PT-forløb";

    /// <summary>Shown when a PT-forløb was started.</summary>
    public const string TrainingProgramStarted = "PT-forløbet er startet.";

    /// <summary>Shown when the Træner already has a PT-forløb with the member (409 <c>ProgramAlreadyStarted</c>).</summary>
    public const string TrainingProgramAlreadyStarted = "Du har allerede et PT-forløb med medlemmet.";

    /// <summary>Shown when the chosen account has no membership, so there is no member to start a PT-forløb with.</summary>
    public const string ProgramMemberNotAMember = "Kontoen er ikke medlem, så du kan ikke starte et PT-forløb med den.";

    /// <summary>The heading of the form that adds a træningspas.</summary>
    public const string AddTrainingSessionHeading = "Tilføj et træningspas";

    /// <summary>The label of the PT-forløb to add a træningspas to.</summary>
    public const string TrainingProgramLabel = "PT-forløb";

    /// <summary>The first choice in the list of PT-forløb.</summary>
    public const string ChooseTrainingProgram = "Vælg et PT-forløb";

    /// <summary>Shown when no PT-forløb is chosen.</summary>
    public const string TrainingProgramRequired = "Vælg et PT-forløb.";

    /// <summary>The button that adds a træningspas.</summary>
    public const string AddTrainingSession = "Tilføj træningspas";

    /// <summary>Shown when a træningspas was added.</summary>
    public const string TrainingSessionAdded = "Træningspasset er tilføjet.";

    /// <summary>Shown under a PT-forløb without træningspas.</summary>
    public const string NoTrainingSessions = "Ingen træningspas endnu.";

    /// <summary>The heading of the Træner's members with an active PT-forløb (#1115).</summary>
    public const string ActiveMembersHeading = "Aktive medlemmer";

    /// <summary>The heading of the Træner's members whose PT-forløb is no longer active (#1115).</summary>
    public const string FormerMembersHeading = "Tidligere medlemmer";

    /// <summary>Shown when the Træner has no member with an active PT-forløb.</summary>
    public const string NoActiveMembers = "Ingen aktive medlemmer.";

    /// <summary>Shown when the Træner has no former member.</summary>
    public const string NoFormerMembers = "Ingen tidligere medlemmer.";

    /// <summary>The sentence for a code Training answers about a PT-forløb (#1331); an unknown code gives the generic sentence.</summary>
    /// <param name="code">Training's <c>code</c>.</param>
    /// <returns>The sentence.</returns>
    public static string ForTrainingProgramCode(string code)
    {
        return code switch
        {
            "ProgramAlreadyStarted" => TrainingProgramAlreadyStarted,
            "ProgramNotFound" => "Du har ikke længere det PT-forløb.",
            "ConcurrentChange" => "PT-forløbet blev ændret samtidig. Prøv igen.",
            _ => ErrorSentences.Generic,
        };
    }

    /// <summary>The heading of the form for a Træner's own Notifikation (#1118).</summary>
    public const string SendNotificationHeading = "Send en notifikation";

    /// <summary>The label of the form's recipient.</summary>
    public const string NotificationRecipientLabel = "Til";

    /// <summary>The recipient that is every active member of the Træner.</summary>
    public const string AllActiveMembers = "Alle aktive medlemmer";

    /// <summary>The label of the form's text.</summary>
    public const string NotificationTextLabel = "Tekst";

    /// <summary>The form's button.</summary>
    public const string SendNotification = "Send notifikation";

    /// <summary>The form without a text.</summary>
    public const string NotificationTextMissing = "Skriv en tekst.";

    /// <summary>A text over Notification's limit.</summary>
    public const string NotificationTextTooLong = "Teksten må højst være 500 tegn.";

    /// <summary>A member who has no PT-forløb with the Træner.</summary>
    public const string NotificationNotYourMember = "Du kan kun sende til dine egne medlemmer.";

    /// <summary>Sent to all, with no active member.</summary>
    public const string NotificationNoActiveMembers = "Du har ingen aktive medlemmer at sende til.";

    /// <summary>The sender of a Notifikation about one of FitLife's own events, in the Notifikationslog (#1118).</summary>
    public const string SentByFitLife = "FitLife";

    /// <summary>The sender of a trainer's Notifikation whose account the page doesn't list.</summary>
    public const string SentByATrainer = "En personlig træner";

    /// <summary>The confirmation, with how many members got the Notifikation.</summary>
    /// <param name="members">How many members it went to.</param>
    /// <returns>The sentence.</returns>
    public static string NotificationSent(int members)
    {
        if (members == 1)
        {
            return "Notifikationen er sendt til 1 medlem.";
        }

        return $"Notifikationen er sendt til {members} medlemmer.";
    }

    /// <summary>The sentence for Notification's refusal of a trainer's Notifikation (#1118).</summary>
    /// <param name="code">The problem details' <c>code</c>.</param>
    /// <returns>The sentence; the generic one for an unknown code or Training being unavailable.</returns>
    public static string ForNotificationCode(string? code)
    {
        return code switch
        {
            "TextMissing" => NotificationTextMissing,
            "TextTooLong" => NotificationTextTooLong,
            "NotYourMember" => NotificationNotYourMember,
            "NoActiveMembers" => NotificationNoActiveMembers,
            _ => ErrorSentences.Generic,
        };
    }
}
