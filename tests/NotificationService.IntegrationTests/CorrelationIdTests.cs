using FitLife.AspNetCore.Testing;
using Microsoft.AspNetCore.Mvc.Testing;

namespace NotificationService.IntegrationTests;

/// <summary>NotificationService runs the correlation ID middleware, so the log lines of a request carry its X-Correlation-ID (#19).</summary>
public sealed class CorrelationIdTests : CorrelationIdTestsBase<Program>
{
    /// <inheritdoc />
    protected override string Endpoint => "/health";

    /// <inheritdoc />
    protected override string CorrelationId => "notification-test-correlation-id";

    /// <inheritdoc />
    protected override WebApplicationFactory<Program> CreateApp()
    {
        return new NotificationServiceFactory();
    }
}
