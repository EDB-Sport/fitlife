using FitLife.AspNetCore.Testing;
using Microsoft.AspNetCore.Mvc.Testing;

namespace NotificationService.IntegrationTests;

/// <summary>
/// The NotificationService rows in docs/domain/ACCESS.md match the service's real endpoints (#489), and its OpenAPI
/// document lists the refusals they give (#784).
/// </summary>
public sealed class AccessTableTests : AccessTableTestsBase<Program>
{
    /// <inheritdoc />
    protected override string ServiceName => "NotificationService";

    /// <inheritdoc />
    protected override WebApplicationFactory<Program> CreateApp()
    {
        return new NotificationServiceFactory();
    }
}
