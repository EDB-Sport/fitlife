using FitLife.AspNetCore.Testing;
using Microsoft.AspNetCore.Mvc.Testing;

namespace BookingService.IntegrationTests;

/// <summary>
/// Booking is closed by default (#369): an endpoint with no authorization metadata needs a token,
/// so a new endpoint can't be left open by mistake.
/// </summary>
public sealed class ClosedByDefaultTests : ClosedByDefaultTestsBase<Program>
{
    /// <inheritdoc />
    protected override WebApplicationFactory<Program> CreateApp()
    {
        return new WebApplicationFactory<Program>();
    }

    /// <inheritdoc />
    protected override string Token => TestTokens.For(Guid.NewGuid());
}
