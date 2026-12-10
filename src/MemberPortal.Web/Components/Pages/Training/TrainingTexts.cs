namespace MemberPortal.Web.Components.Pages.Training;

/// <summary>The Danish text of the member's PT-forløb and Samtykke pages (#1331, #1114, #1327).</summary>
public static class TrainingTexts
{
    /// <summary>The heading of <c>/mine-pt-forloeb</c>.</summary>
    public const string Heading = "Mine PT-forløb";

    /// <summary>Shown when the member has no PT-forløb.</summary>
    public const string NoTrainingPrograms = "Du har ikke noget PT-forløb endnu. Din personlige træner starter det.";

    /// <summary>Shown when Training can't list the PT-forløb.</summary>
    public const string TrainingProgramsUnavailable = "Vi kan ikke hente dine PT-forløb lige nu. Prøv igen om lidt.";

    /// <summary>Shown under a PT-forløb without træningspas.</summary>
    public const string NoTrainingSessions = "Ingen træningspas endnu.";

    /// <summary>The heading of one PT-forløb, e.g. "PT-forløb fra 01-12-2026".</summary>
    public const string ProgramFrom = "PT-forløb fra";

    /// <summary>The heading of <c>/mit-samtykke</c> (#1327).</summary>
    public const string ConsentHeading = "Mit samtykke";

    /// <summary>The heading over the member's personlige trænere.</summary>
    public const string TrainersHeading = "Dine personlige trænere";

    /// <summary>Shown when the member has no PT-forløb, so no personlig træner to give a Samtykke to.</summary>
    public const string NoTrainers = "Du har ingen personlige trænere endnu. Din personlige træner starter et PT-forløb.";

    /// <summary>Shown when Training can't list the member's PT-forløb or their Samtykke.</summary>
    public const string ConsentUnavailable = "Vi kan ikke hente dit samtykke lige nu. Prøv igen om lidt.";

    /// <summary>The button that gives the Samtykke.</summary>
    public const string GiveConsent = "Giv samtykke";

    /// <summary>The button that withdraws the Samtykke.</summary>
    public const string WithdrawConsent = "Træk samtykke tilbage";

    /// <summary>Shown when the Samtykke was given.</summary>
    public const string ConsentGiven = "Samtykket er givet.";

    /// <summary>Shown when the Samtykke was withdrawn.</summary>
    public const string ConsentWithdrawn = "Samtykket er trukket tilbage.";

    /// <summary>Training's 404 <c>ConsentNotGiven</c> on withdrawing.</summary>
    public const string ConsentNotGiven = "Du har ikke givet samtykke til den personlige træner.";

    /// <summary>Training's 404 <c>NotAMember</c>: the account behind the token is not a member.</summary>
    public const string ConsentNotAMember = "Din konto er ikke medlem, så du kan ikke give samtykke.";

    /// <summary>Training's <c>ConcurrentChange</c> on giving or withdrawing.</summary>
    public const string ConsentConcurrentChange = "Dit samtykke blev ændret imens. Prøv igen.";

    /// <summary>The sentence for Training's <c>code</c> on giving or withdrawing a Samtykke, never its text.</summary>
    /// <param name="code">The <c>code</c>, or <see langword="null"/> when the answer had none.</param>
    /// <returns>The code's sentence, or <see cref="ErrorSentences.Generic"/> for a code the page has no sentence for.</returns>
    public static string ForConsentCode(string? code)
    {
        return code switch
        {
            "ConsentNotGiven" => ConsentNotGiven,
            "NotAMember" => ConsentNotAMember,
            "ConcurrentChange" => ConsentConcurrentChange,
            "MembershipUnavailable" => ErrorSentences.MembershipUnavailable,
            _ => ErrorSentences.Generic,
        };
    }

    /// <summary>The heading over the log of who read the member's helbredsdata.</summary>
    public const string ReadsHeading = "Læsninger af dine helbredsdata";

    /// <summary>Shown when nobody has read the member's helbredsdata yet.</summary>
    public const string NoReads = "Ingen har læst dine helbredsdata endnu.";

    /// <summary>Shown when Training can't list the reads.</summary>
    public const string ReadsUnavailable = "Vi kan ikke hente læsningerne af dine helbredsdata lige nu. Prøv igen om lidt.";

    /// <summary>Before the personlige træner in one read, e.g. "Læst af din personlige træner (PT-forløb fra 01-12-2026)".</summary>
    public const string ReadBy = "Læst af";

    /// <summary>The personlige træner in one read, when Training's answer matches no PT-forløb on the page.</summary>
    public const string Trainer = "din personlige træner";


    /// <summary>A træningspas the træner has written nothing on yet (#1114).</summary>
    public const string NoDataYet = "Din træner har ikke skrevet træningsdata eller helbredsdata på træningspasset endnu.";

    /// <summary>The caption of a træningspas's table of øvelser.</summary>
    public const string Exercises = "Øvelser";

    /// <summary>The column with an øvelse's name.</summary>
    public const string Exercise = "Øvelse";

    /// <summary>The column with the number of sets.</summary>
    public const string Sets = "Sæt";

    /// <summary>The column with the repetitions in each set.</summary>
    public const string Repetitions = "Gentagelser";

    /// <summary>The column with the load in kilograms.</summary>
    public const string Load = "Belastning";

    /// <summary>Before the træner's notes on a træningspas.</summary>
    public const string Notes = "Noter";

    /// <summary>The label of the pulse in the helbredsdata.</summary>
    public const string Pulse = "Puls";

    /// <summary>The label of the weight in the helbredsdata.</summary>
    public const string Weight = "Vægt";

    /// <summary>The link that downloads all the member's træningsdata and helbredsdata as a file (#1114).</summary>
    public const string ExportLink = "Hent alle dine træningsdata og helbredsdata som fil (JSON)";

    /// <summary>When the file couldn't be made because Training didn't answer (#1114).</summary>
    public const string ExportUnavailable = "Vi kan ikke hente dine data til filen lige nu. Prøv igen om lidt.";
}
