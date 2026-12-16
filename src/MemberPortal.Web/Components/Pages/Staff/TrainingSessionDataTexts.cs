using System.Globalization;
using MemberPortal.Web.Clients.Training;

namespace MemberPortal.Web.Components.Pages.Staff;

/// <summary>The Danish texts of the forms on each træningspas of <c>/personale/pt-forloeb</c> (#1113).</summary>
public static class TrainingSessionDataTexts
{
    /// <summary>The legend of the form for træningsdata.</summary>
    public const string TrainingDataLegend = "Træningsdata";

    /// <summary>Under the legend: a new save replaces what was written.</summary>
    public const string TrainingDataHint = "Skriv øvelserne og dine noter. Når du gemmer, erstatter de det, der stod før. Tomme rækker bliver ikke gemt.";

    /// <summary>The label of an exercise's name.</summary>
    public const string ExerciseLabel = "Øvelse";

    /// <summary>The label of an exercise's sets.</summary>
    public const string SetsLabel = "Sæt";

    /// <summary>The label of an exercise's repetitions.</summary>
    public const string RepetitionsLabel = "Gentagelser";

    /// <summary>The label of an exercise's load.</summary>
    public const string LoadLabel = "Belastning (kg)";

    /// <summary>The label of the notes.</summary>
    public const string NotesLabel = "Noter";

    /// <summary>The button that saves the træningsdata.</summary>
    public const string SaveTrainingData = "Gem træningsdata";

    /// <summary>Shown when the træningsdata were saved.</summary>
    public const string TrainingDataSaved = "Træningsdataene er gemt.";

    /// <summary>Shown when Training says the træningsdata are incomplete (400 <c>TrainingDataInvalid</c>).</summary>
    public const string TrainingDataInvalid = "Giv hver øvelse et navn, mindst ét sæt og mindst én gentagelse, eller skriv en note.";

    /// <summary>The legend of the form for helbredsdata.</summary>
    public const string HealthDataLegend = "Helbredsdata";

    /// <summary>Under the legend: helbredsdata are saved only with the member's Samtykke, and not shown here.</summary>
    public const string HealthDataHint = "Gemmes kun, hvis medlemmet har givet dig samtykke. Du læser dem ikke her: hver læsning bliver vist for medlemmet.";

    /// <summary>The label of the pulse.</summary>
    public const string PulseLabel = "Puls (slag i minuttet)";

    /// <summary>The label of the weight.</summary>
    public const string WeightLabel = "Vægt (kg)";

    /// <summary>The button that saves the helbredsdata.</summary>
    public const string SaveHealthData = "Gem helbredsdata";

    /// <summary>Shown when the helbredsdata were saved.</summary>
    public const string HealthDataSaved = "Helbredsdataene er gemt.";

    /// <summary>Shown when there is no pulse or weight above 0 (400 <c>HealthDataInvalid</c>).</summary>
    public const string HealthDataInvalid = "Skriv en puls eller en vægt over 0.";

    /// <summary>Shown when the member gave the Træner no Samtykke (403 <c>ConsentNotGiven</c>).</summary>
    public const string ConsentNotGiven = "Medlemmet har ikke givet dig samtykke til helbredsdata, så de er ikke gemt.";

    private static readonly CultureInfo Danish = CultureInfo.GetCultureInfo("da-DK");

    /// <summary>The heading of a træningspas: its start, in Danish.</summary>
    /// <param name="start">When it starts.</param>
    /// <returns>The heading.</returns>
    public static string SessionHeading(DateTimeOffset start)
    {
        return $"Træningspas {StaffTime.InDanish(start)}";
    }

    /// <summary>One written exercise, e.g. "Squat: 3 sæt × 8 gentagelser, 62,5 kg".</summary>
    /// <param name="exercise">The exercise.</param>
    /// <returns>The line.</returns>
    public static string ExerciseLine(Exercise exercise)
    {
        ArgumentNullException.ThrowIfNull(exercise);
        return string.Create(Danish, $"{exercise.Name}: {exercise.Sets} sæt × {exercise.Repetitions} gentagelser, {exercise.Load:0.##} kg");
    }

    /// <summary>The træningsdata written on a træningspas, one line per exercise and then the notes; none before they are written.</summary>
    /// <param name="data">The træningsdata, or null.</param>
    /// <returns>The lines.</returns>
    public static IEnumerable<string> WrittenLines(TrainingData? data)
    {
        if (data is null)
        {
            return [];
        }

        IEnumerable<string> lines = data.Exercises.Select(ExerciseLine);
        if (data.Notes is not null)
        {
            lines = lines.Append(data.Notes);
        }

        return lines;
    }

    /// <summary>The sentence for a code Training refused the data with.</summary>
    /// <param name="code">The code.</param>
    /// <returns>The sentence.</returns>
    public static string ForCode(string code)
    {
        return code switch
        {
            "TrainingDataInvalid" => TrainingDataInvalid,
            "HealthDataInvalid" => HealthDataInvalid,
            "ConsentNotGiven" => ConsentNotGiven,
            "SessionNotFound" => "Træningspasset findes ikke længere.",
            _ => StaffTexts.ForTrainingProgramCode(code),
        };
    }
}
