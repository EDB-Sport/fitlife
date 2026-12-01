using System.Globalization;
using MemberPortal.Web.DevTools;

namespace MemberPortal.Web.Components.Pages;

/// <summary>
/// The local status page (#713): one row per service, with its version, up or down, and the response time (#714,
/// #716), one row per RabbitMQ queue with its message and consumer counts (#715), the feature progress from the
/// generated file (#723), the log-in as a demo account (<see cref="DemoLogIn"/>, #718), the Booking flow buttons
/// (<see cref="BookingFlow"/>, #719) and the Membership ones (<see cref="MembershipFlow"/>, #720), and Notification's
/// delivery log (<see cref="DeliveryLog"/>, #722). It also says how to run the stack and the Newman collection and links
/// to the tools a teammate needs (#717), and how to run the smoke collection (<see cref="SmokeRun"/>, #724). It renders
/// statically, so the portal reads the services, RabbitMQ and the file, and the browser calls only the portal.
/// </summary>
/// <param name="statusReader">Reads every service's <c>/health</c>.</param>
/// <param name="queueStatusReader">Reads RabbitMQ's queues.</param>
/// <param name="featureStatusReader">Reads the feature status file <c>tools/dev/feature-status.sh</c> generates.</param>
/// <param name="configuration">Holds the two link addresses that are not on the gateway's own address (#717).</param>
public partial class StatusPage(
    IServiceStatusReader statusReader,
    IQueueStatusReader queueStatusReader,
    IFeatureStatusReader featureStatusReader,
    IConfiguration configuration)
{
    /// <summary>The RabbitMQ management UI's address on the host: its port follows <c>PORT_OFFSET</c> (#585, #717).</summary>
    public const string RabbitMqManagementUrlConfigurationKey = "DevTools:Links:RabbitMqManagementUrl";

    /// <summary>The Vault UI's address on the host: its port follows <c>PORT_OFFSET</c> (#585, #717).</summary>
    public const string VaultUrlConfigurationKey = "DevTools:Links:VaultUrl";

    private IReadOnlyList<ServiceStatus> Services { get; set; } = [];

    private IReadOnlyList<QueueStatus>? Queues { get; set; }

    private FeatureStatus? Features { get; set; }

    private string? RabbitMqManagementUrl => configuration[RabbitMqManagementUrlConfigurationKey];

    private string? VaultUrl => configuration[VaultUrlConfigurationKey];

    /// <inheritdoc />
    protected override async Task OnInitializedAsync()
    {
        // All at the same time: one slow read must not wait for the others
        Task<IReadOnlyList<ServiceStatus>> services = statusReader.ReadAllAsync(CancellationToken.None);
        Task<IReadOnlyList<QueueStatus>?> queues = queueStatusReader.ReadAllAsync(CancellationToken.None);
        Task<FeatureStatus?> features = featureStatusReader.ReadAsync(CancellationToken.None);

        Services = await services.ConfigureAwait(false);
        Queues = await queues.ConfigureAwait(false);
        Features = await features.ConfigureAwait(false);
    }

    private static string Version(ServiceStatus service)
    {
        if (service.Version is not { } version)
        {
            return "–";
        }

        return version;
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
