using MembershipService.Domain;

namespace MembershipService.Tests;

/// <summary>The monthly charge in the aggregate (UC18, #753); the whole run is in <see cref="ChargeMonthlyFeeHandlerTests"/>.</summary>
public sealed class MembershipChargeTests
{
    private static readonly DateOnly Joined = new(2026, 11, 24);
    private static readonly DateOnly ChargeDay = new(2026, 12, 1);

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

    [Test]
    public void TryStartMonthlyCharge_CancelledBeforeTheChargeDay_IsTrue()
    {
        // Arrange: notice given in November, so the last training day is 31 December
        Membership membership = CancelledMembership(new DateOnly(2026, 11, 28));

        // Act
        bool isDue = membership.TryStartMonthlyCharge(ChargeDay);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(isDue, Is.True);
            Assert.That(membership.LastCharge, Is.EqualTo(new MembershipCharge(ChargeDay)));
        });
    }

    [Test]
    public void TryStartMonthlyCharge_CancelledDuringAPause_IsTrue()
    {
        // Arrange: a cancelled membership is Opsagt inside a pause period too
        Membership membership = ActiveMembership();
        membership.Pause(ChargeDay, new DateOnly(2026, 12, 31), Joined);
        membership.Cancel(new DateOnly(2026, 11, 28));

        // Act
        bool isDue = membership.TryStartMonthlyCharge(ChargeDay);

        // Assert
        Assert.That(isDue, Is.True);
    }

    [Test]
    public void TryStartMonthlyCharge_ForACancelledMembershipThatWasChargedThatMonth_IsFalse()
    {
        // Arrange
        Membership membership = CancelledMembership(new DateOnly(2026, 11, 28));
        membership.TryStartMonthlyCharge(ChargeDay);

        // Act
        bool isDue = membership.TryStartMonthlyCharge(ChargeDay);

        // Assert
        Assert.That(isDue, Is.False);
    }

    [Test]
    public void TryStartMonthlyCharge_AfterTheLastTrainingDay_IsFalse()
    {
        // Arrange: the last training day is 31 December, so the membership is Afsluttet on 1 January
        Membership membership = CancelledMembership(new DateOnly(2026, 11, 28));

        // Act
        bool isDue = membership.TryStartMonthlyCharge(new DateOnly(2027, 1, 1));

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(isDue, Is.False);
            Assert.That(membership.LastCharge, Is.Null);
        });
    }

    private static Membership ActiveMembership()
    {
        var membership = Membership.Start(Guid.NewGuid(), Joined);
        membership.MarkPaid();
        return membership;
    }

    private static Membership CancelledMembership(DateOnly cancelledOn)
    {
        Membership membership = ActiveMembership();
        membership.Cancel(cancelledOn);
        return membership;
    }
}
