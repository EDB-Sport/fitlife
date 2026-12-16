using MemberPortal.Web.Clients.Training;
using Microsoft.AspNetCore.Components;

namespace MemberPortal.Web.Components.Pages.Staff;

/// <summary>
/// The two forms on each træningspas (#1113): the Træner writes its træningsdata, and the member's helbredsdata, which Training
/// stores only with the member's Samtykke. Each form is named after its træningspas, so the page knows which one was sent.
/// </summary>
public partial class StaffTrainingPrograms
{
    private const string TrainingDataPrefix = "traeningsdata";

    private const string HealthDataPrefix = "helbredsdata";

    // Bound from whichever træningspas's form was sent: the form names differ, the field names don't
    [SupplyParameterFromForm(Name = nameof(TrainingDataFields))]
    private TrainingDataForm? TrainingDataFormValues { get; set; }

    private TrainingDataForm TrainingDataFields => (TrainingDataFormValues ??= new TrainingDataForm()).WithAllRows();

    [SupplyParameterFromForm(Name = nameof(HealthDataFields))]
    private HealthDataForm? HealthDataFormValues { get; set; }

    private HealthDataForm HealthDataFields => HealthDataFormValues ??= new HealthDataForm();

    // A form's name, or one of its fields' ids, unique on the page: e.g. traeningsdata-<id>-ovelse-1
    private static string FieldId(string prefix, TrainingSessionResponse session, string? field = null, int? row = null)
    {
        string id = $"{prefix}-{session.Id}";
        if (field is not null)
        {
            id += $"-{field}";
        }

        if (row is not null)
        {
            id += $"-{row + 1}";
        }

        return id;
    }

    private async Task RecordTrainingDataAsync(Guid memberId, Guid sessionId)
    {
        var data = TrainingDataFields.ToTrainingData();
        bool saved = await SendAsync(
                () => trainingClient.RecordTrainingDataAsync(memberId, sessionId, data, CancellationToken.None),
                TrainingSessionDataTexts.TrainingDataSaved,
                TrainingSessionDataTexts.ForCode)
            .ConfigureAwait(false);
        if (saved)
        {
            TrainingDataFormValues = new TrainingDataForm();
        }
    }

    private async Task RecordHealthDataAsync(Guid memberId, Guid sessionId)
    {
        var data = new HealthData(HealthDataFields.Pulse, HealthDataFields.Weight);
        bool saved = await SendAsync(
                () => trainingClient.RecordHealthDataAsync(memberId, sessionId, data, CancellationToken.None),
                TrainingSessionDataTexts.HealthDataSaved,
                TrainingSessionDataTexts.ForCode)
            .ConfigureAwait(false);
        if (saved)
        {
            HealthDataFormValues = new HealthDataForm();
        }
    }

    /// <summary>The fields of the form for træningsdata: a few exercise rows and the notes. Training checks the values.</summary>
    internal sealed class TrainingDataForm
    {
        /// <summary>How many exercise rows the form has.</summary>
        public const int Rows = 3;

        public List<ExerciseRow> Exercises { get; set; } = [];

        public string? Notes { get; set; }

        /// <summary>Gives the form all its rows; a post sends only the rows the browser filled in.</summary>
        /// <returns>The form.</returns>
        public TrainingDataForm WithAllRows()
        {
            while (Exercises.Count < Rows)
            {
                Exercises.Add(new ExerciseRow());
            }

            return this;
        }

        /// <summary>The træningsdata: every row with anything in it, an empty field as 0, so Training says what is missing.</summary>
        /// <returns>The træningsdata.</returns>
        public TrainingData ToTrainingData()
        {
            Exercise[] exercises =
            [
                .. Exercises.Where(row => !row.IsEmpty)
                    .Select(row => new Exercise(row.Name?.Trim() ?? string.Empty, row.Sets.GetValueOrDefault(), row.Repetitions.GetValueOrDefault(), row.Load.GetValueOrDefault())),
            ];
            string? notes = null;
            if (!string.IsNullOrWhiteSpace(Notes))
            {
                notes = Notes.Trim();
            }

            return new TrainingData(exercises, notes);
        }
    }

    /// <summary>One exercise row of the form.</summary>
    internal sealed class ExerciseRow
    {
        public string? Name { get; set; }

        public int? Sets { get; set; }

        public int? Repetitions { get; set; }

        public decimal? Load { get; set; }

        /// <summary>Gets a value indicating whether nothing was written in the row.</summary>
        public bool IsEmpty => string.IsNullOrWhiteSpace(Name) && Sets is null && Repetitions is null && Load is null;
    }

    /// <summary>The fields of the form for helbredsdata. Training checks the values.</summary>
    internal sealed class HealthDataForm
    {
        public int? Pulse { get; set; }

        public decimal? Weight { get; set; }
    }
}
