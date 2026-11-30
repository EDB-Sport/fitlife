using System.Globalization;
using MemberPortal.Web.DevTools;

namespace MemberPortal.Web.Components.Pages;

/// <summary>
/// The local status page (#713): one row per service, up or down, with the response time (#714), and the feature
/// progress from the generated file (#723). It renders statically, so the portal reads the services and the file,
/// and the browser calls nothing.
/// </summary>
/// <param name="statusReader">Reads every service's <c>/health</c>.</param>
/// <param name="featureStatusReader">Reads the feature status file <c>tools/dev/feature-status.sh</c> generates.</param>
public partial class StatusPage(IServiceStatusReader statusReader, IFeatureStatusReader featureStatusReader)
{
    private IReadOnlyList<ServiceStatus> Services { get; set; } = [];

    private FeatureStatus? Features { get; set; }

    /// <inheritdoc />
    protected override async Task OnInitializedAsync()
    {
        Services = await statusReader.ReadAllAsync(CancellationToken.None).ConfigureAwait(false);
        Features = await featureStatusReader.ReadAsync(CancellationToken.None).ConfigureAwait(false);
    }

    private static string UpOrDown(ServiceStatus service)
    {
        if (service.IsUp)
        {
            return "oppe";
        }

        return "nede";
    }

    private static string BadgeClass(ServiceStatus service)
    {
        if (service.IsUp)
        {
            return "text-bg-success";
        }

        return "text-bg-danger";
    }

    private static string ResponseTime(ServiceStatus service)
    {
        if (service.ResponseTime is not { } responseTime)
        {
            return "–";
        }

        return string.Create(CultureInfo.InvariantCulture, $"{responseTime.TotalMilliseconds:F0} ms");
    }
}
