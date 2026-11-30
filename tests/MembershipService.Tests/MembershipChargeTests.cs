using MembershipService.Domain;

namespace MembershipService.Tests;

/// <summary>The monthly charge in the aggregate (UC18, #753); the whole run is in <see cref="ChargeMonthlyFeeHandlerTests"/>.</summary>
public sealed class MembershipChargeTests
{
    private static readonly DateOnly Joined = new(2026, 11, 24);

    [TestCase(MembershipStatus.PaymentMissing)]
    [TestCase(MembershipStatus.Paused)]
    public void RegisterDeclinedCharge_WhenTheStoredStatusIsNotActive_ChangesNothing(MembershipStatus status)
    {
        // Arrange: only a stored Aktiv becomes Betaling mangler; any other state is not the charge's to change
        var membership = Membership.Restore(Guid.NewGuid(), Guid.NewGuid(), MembershipType.Standard, status, Joined);

        // Act
        membership.RegisterDeclinedCharge(Joined);

        // Assert
        Assert.That(membership.Status, Is.EqualTo(status));
    }
}
