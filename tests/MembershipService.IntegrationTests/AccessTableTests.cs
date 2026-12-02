using FitLife.AspNetCore.Testing;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MembershipService.IntegrationTests;

/// <summary>
/// The MembershipService rows in docs/domain/ACCESS.md match the service's real endpoints (#489), and its OpenAPI
/// document lists the refusals they give (#784).
/// </summary>
public sealed class AccessTableTests : AccessTableTestsBase<Program>
{
    /// <inheritdoc />
    protected override string ServiceName => "MembershipService";

    /// <inheritdoc />
    protected override WebApplicationFactory<Program> CreateApp()
    {
        return new MembershipFactory();
    }
}
