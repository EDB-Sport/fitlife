using FitLife.AspNetCore.Testing;
using Microsoft.AspNetCore.Mvc.Testing;

namespace NotificationService.IntegrationTests;

/// <summary>The service logs its name and version when it starts, so every release can be found in Loki.</summary>
public sealed class StartupLogTests : StartupLogTestsBase<Program>
{
    /// <inheritdoc />
    protected override string ServiceName => "NotificationService";

    /// <inheritdoc />
    protected override string Version => "0.1.0";

    /// <inheritdoc />
    protected override WebApplicationFactory<Program> CreateApp()
    {
        return new NotificationServiceFactory();
    }
}
