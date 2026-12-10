using FitLife.AspNetCore.Testing;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MembershipService.IntegrationTests;

/// <summary>
/// Membership is closed by default (#368): an endpoint with no authorization metadata needs a token,
/// so a new endpoint can't be left open by mistake.
/// </summary>
public sealed class ClosedByDefaultTests : ClosedByDefaultTestsBase<Program>
{
    /// <inheritdoc />
    protected override WebApplicationFactory<Program> CreateApp()
    {
        return new MembershipFactory();
    }

    /// <inheritdoc />
    protected override string Token => TestTokens.For(TestTokens.NewAccountId());
}
