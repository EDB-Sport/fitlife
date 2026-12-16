using FitLife.Authentication;
using MemberPortal.Web.Clients.Training;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;

namespace MemberPortal.Web.Components.Pages.Training;

/// <summary>
/// The page <c>/mine-pt-forloeb</c> (#1331): the logged-in member's PT-forløb in Training, each with its træningspas. The
/// personlige træner starts a PT-forløb and adds its træningspas; the member only reads them. Times are shown as Training
/// sends them, as on <c>/mine-hold</c>.
/// </summary>
/// <param name="trainingClient">Training, through the gateway, with the cookie's token.</param>
[Authorize(Policy = FitLifePolicies.Medlem)]
public partial class MyTrainingPrograms(ITrainingClient trainingClient)
{
    // Null until Training has answered, and when it can't be read
    private IReadOnlyList<TrainingProgramResponse>? Programs { get; set; }

    private string? ErrorSentence { get; set; }

    // "fejl" when the export route sent the member back because Training didn't answer (#1114)
    [SupplyParameterFromQuery(Name = "eksport")]
    private string? Export { get; set; }

    /// <inheritdoc />
    protected override async Task OnInitializedAsync()
    {
        try
        {
            Programs = await trainingClient.GetMyTrainingProgramsAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (TrainingUnavailableException)
        {
            ErrorSentence = TrainingTexts.TrainingProgramsUnavailable;
        }
    }
}
