namespace MemberPortal.Web.Components.Pages.Training;

/// <summary>The Danish text of the member's PT-forløb page (#1331, #1114).</summary>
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
