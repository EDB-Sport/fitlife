using FitLife.Authentication;
using MemberPortal.Web.Clients.Training;

namespace MemberPortal.Web.Components.Pages.Training;

/// <summary>
/// <c>/mine-pt-forloeb/eksport</c> (#1114): the logged-in member downloads Training's export of all their træningsdata and
/// helbredsdata as a JSON file. A link, not a form: a GET changes nothing here, and Training logs the read.
/// </summary>
public static class MyTrainingDataExport
{
    /// <summary>The name the browser saves the file under.</summary>
    public const string FileName = "fitlife-traeningsdata.json";

    /// <summary>The query value that sends the member back to <c>/mine-pt-forloeb</c> with a sentence when Training didn't answer.</summary>
    public const string Failed = "fejl";

    /// <summary>Maps the export for Medlem only; anyone else goes to the log-in page or <c>/ingen-adgang</c>, as for a page.</summary>
    /// <param name="endpoints">The portal's routes.</param>
    /// <returns>The route.</returns>
    public static IEndpointConventionBuilder MapMyTrainingDataExport(this IEndpointRouteBuilder endpoints)
    {
        return endpoints.MapGet(PortalRoutes.MyTrainingDataExport, ServeAsync).RequireAuthorization(FitLifePolicies.Medlem);
    }

    private static async Task<IResult> ServeAsync(ITrainingClient training, CancellationToken cancellationToken)
    {
        try
        {
            byte[] file = await training.GetMyTrainingDataExportAsync(cancellationToken).ConfigureAwait(false);
            return Results.File(file, "application/json", FileName);
        }
        catch (TrainingUnavailableException)
        {
            return Results.LocalRedirect($"{PortalRoutes.MyTrainingPrograms}?eksport={Failed}");
        }
    }
}
