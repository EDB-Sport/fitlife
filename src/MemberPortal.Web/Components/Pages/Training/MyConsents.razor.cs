using FitLife.Authentication;
using FitLife.Health;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Training;
using MemberPortal.Web.Components.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;

namespace MemberPortal.Web.Components.Pages.Training;

/// <summary>
/// The member's page <c>/mit-samtykke</c> (#1327): each personlige træner the member has a PT-forløb with, with the button
/// that gives or withdraws the Samtykke to share helbredsdata, and the log of who read them. The trainers come from the
/// member's PT-forløb: no endpoint tells a member a trainer's name, so each is labelled by the PT-forløb that identified
/// them. The forms are static, as on <c>/mine-hold</c>.
/// </summary>
/// <param name="trainingClient">Training, through the gateway, with the cookie's token.</param>
[Authorize(Policy = FitLifePolicies.Medlem)]
public partial class MyConsents(ITrainingClient trainingClient)
{
    /// <summary>The name of the form that gives a Samtykke.</summary>
    public const string GiveFormName = "giv-samtykke";

    /// <summary>The name of the form that withdraws a Samtykke.</summary>
    public const string WithdrawFormName = "traek-samtykke-tilbage";

    // The trainer whose "Giv samtykke" was pressed: the button's value
    [SupplyParameterFromForm(FormName = GiveFormName)]
    private Guid? GiveTrainerId { get; set; }

    // The trainer whose "Træk samtykke tilbage" was pressed: the button's value
    [SupplyParameterFromForm(FormName = WithdrawFormName)]
    private Guid? WithdrawTrainerId { get; set; }

    // Null until Training has answered, and when it can't be read
    private IReadOnlyList<TrainingProgramResponse>? Programs { get; set; }

    private IReadOnlyList<ConsentResponse>? Consents { get; set; }

    private IReadOnlyList<HealthDataReadResponse>? Reads { get; set; }

    // Each PT-forløb's personlige træner, with whether the member has given that trainer their Samtykke
    private IEnumerable<TrainerConsent> Trainers =>
        (Programs ?? []).Select(program => new TrainerConsent(program.TrainerId, program.StartedAt, HasConsent(program.TrainerId)));

    private string? ConfirmationSentence { get; set; }

    private string? ErrorSentence { get; set; }

    /// <inheritdoc />
    protected override async Task OnInitializedAsync()
    {
        await LoadAsync().ConfigureAwait(false);
    }

    private async Task LoadAsync()
    {
        // Both lists are kept out of the page until both have answered: a row with the wrong button, because the Samtykke
        // couldn't be read, is worse than no rows at all
        IReadOnlyList<TrainingProgramResponse> programs;
        IReadOnlyList<ConsentResponse> consents;
        try
        {
            programs = await trainingClient.GetMyTrainingProgramsAsync(CancellationToken.None).ConfigureAwait(false);
            consents = await trainingClient.GetMyConsentsAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (TrainingUnavailableException)
        {
            ErrorSentence = TrainingTexts.ConsentUnavailable;
            return;
        }

        Programs = programs;
        Consents = consents;

        try
        {
            Reads = await trainingClient.GetMyHealthDataReadsAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (TrainingUnavailableException)
        {
            ErrorSentence ??= TrainingTexts.ReadsUnavailable;
        }
    }

    private bool HasConsent(Guid trainerId)
    {
        return (Consents ?? []).Any(consent => consent.TrainerId == trainerId);
    }

    // The personlige træner in one read: the PT-forløb that identifies them, when the page lists one
    private string TrainerLabel(Guid trainerId)
    {
        TrainingProgramResponse? program = (Programs ?? []).FirstOrDefault(program => program.TrainerId == trainerId);
        if (program is null)
        {
            return TrainingTexts.Trainer;
        }

        return $"{TrainingTexts.Trainer} ({TrainingTexts.ProgramFrom} {StartDate(program.StartedAt)})";
    }

    private static string TrainerRow(TrainerConsent trainer)
    {
        return $"{TrainingTexts.ProgramFrom} {StartDate(trainer.StartedAt)}";
    }

    private static string StartDate(DateTimeOffset startedAt)
    {
        return DanishDateTimeFormat.FormatDate(DanishDate.Of(startedAt));
    }

    private async Task GiveAsync()
    {
        if (GiveTrainerId is not Guid trainerId)
        {
            ErrorSentence = ErrorSentences.Generic;
            return;
        }

        await SendAsync(() => trainingClient.GiveConsentAsync(trainerId, CancellationToken.None), TrainingTexts.ConsentGiven).ConfigureAwait(false);
    }

    private async Task WithdrawAsync()
    {
        if (WithdrawTrainerId is not Guid trainerId)
        {
            ErrorSentence = ErrorSentences.Generic;
            return;
        }

        await SendAsync(() => trainingClient.WithdrawConsentAsync(trainerId, CancellationToken.None), TrainingTexts.ConsentWithdrawn).ConfigureAwait(false);
    }

    // The confirmation when Training did what was asked, then the lists again; otherwise the code's sentence
    private async Task SendAsync(Func<Task<ClientResult<int?>>> call, string confirmation)
    {
        try
        {
            ClientResult<int?> answer = await call().ConfigureAwait(false);
            if (!answer.IsOk)
            {
                ErrorSentence = TrainingTexts.ForConsentCode(answer.Code);
                return;
            }
        }
        catch (TrainingUnavailableException)
        {
            ErrorSentence = ErrorSentences.Generic;
            return;
        }

        ConfirmationSentence = confirmation;
        await LoadAsync().ConfigureAwait(false);
    }

    /// <summary>One personlig træner the member has a PT-forløb with, and whether the Samtykke is given.</summary>
    private sealed record TrainerConsent(Guid TrainerId, DateTimeOffset StartedAt, bool HasSamtykke);
}
