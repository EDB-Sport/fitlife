using FitLife.AspNetCore.Testing;
using Microsoft.AspNetCore.Mvc.Testing;

namespace TrainingService.IntegrationTests;

/// <summary>
/// The TrainingService rows in docs/domain/ACCESS.md match the service's real endpoints (#489), and its OpenAPI document
/// lists the refusals they give (#784).
/// </summary>
public sealed class AccessTableTests : AccessTableTestsBase<Program>
{
    /// <inheritdoc />
    protected override string ServiceName => "TrainingService";

    /// <inheritdoc />
    protected override WebApplicationFactory<Program> CreateApp()
    {
        return new TrainingServiceFactory();
    }
}
