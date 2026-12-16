using MembershipService.Domain;

namespace MembershipService.Tests;

/// <summary>The monthly charge in the aggregate (UC18, #753); the whole run is in <see cref="ChargeMonthlyFeeHandlerTests"/>.</summary>
public sealed class MembershipChargeTests
{
    private static readonly DateOnly Joined = new(2026, 11, 24);
    private static readonly DateOnly ChargeDay = new(2026, 12, 1);

    [Test]
    public void TryStartMonthlyCharge_ForAStaffMembership_IsNeverCharged()
    {
        // Arrange: staff pay no membership fee (#1140)
        var membership = Membership.StartForStaff(Guid.NewGuid(), Joined, new DateTimeOffset(2026, 11, 24, 9, 0, 0, TimeSpan.Zero));

        // Act
        bool charged = membership.TryStartMonthlyCharge(ChargeDay);

        // Assert
        Assert.That((charged, membership.Status), Is.EqualTo((false, MembershipStatus.Active)));
    }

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
    public void RegisterPayment_ForACancelledMembershipWithADeclinedCharge_IsPaidOnce()
    {
        // Arrange: Opsagt, and the charge of the notice period didn't go through (#920)
        Membership membership = CancelledMembership(new DateOnly(2026, 11, 28));
        membership.TryStartMonthlyCharge(ChargeDay);
        membership.RegisterDeclinedCharge(ChargeDay);

        // Act
        PaymentResult first = membership.RegisterPayment();
        PaymentResult second = membership.RegisterPayment();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(first, Is.EqualTo(PaymentResult.Paid));
            Assert.That(second, Is.EqualTo(PaymentResult.NothingIsOwed));
            Assert.That(membership.Status, Is.EqualTo(MembershipStatus.Cancelled));
        });
    }

    [Test]
    public void RegisterPayment_ForACancelledMembershipWithoutADeclinedCharge_IsNothingOwed()
    {
        // Arrange
        Membership membership = CancelledMembership(new DateOnly(2026, 11, 28));

        // Act
        PaymentResult result = membership.RegisterPayment();

        // Assert
        Assert.That(result, Is.EqualTo(PaymentResult.NothingIsOwed));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void RegisterDeclinedCharge_ForACancelledMembership_KeepsTheLastTrainingDayAndTheEnd(bool isPaid)
    {
        // Arrange
        Membership membership = CancelledMembership(new DateOnly(2026, 11, 28));
        membership.TryStartMonthlyCharge(ChargeDay);
        membership.RegisterDeclinedCharge(ChargeDay);

        // Act
        if (isPaid)
        {
            membership.RegisterPayment();
        }

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(membership.LastTrainingDay, Is.EqualTo(new DateOnly(2026, 12, 31)));
            Assert.That(membership.StatusOn(new DateOnly(2026, 12, 31)), Is.EqualTo(MembershipStatus.Cancelled));
            Assert.That(membership.StatusOn(new DateOnly(2027, 1, 1)), Is.EqualTo(MembershipStatus.Ended));
        });
    }

    [Test]
    public void RegisterDeclinedCharge_ForACancelledMembership_StartsNoPaymentDeadline()
    {
        // Arrange: only Betaling mangler has a payment deadline (#863); an Opsagt membership ends on its last training day
        Membership membership = CancelledMembership(new DateOnly(2026, 11, 28));
        membership.TryStartMonthlyCharge(ChargeDay);

        // Act
        membership.RegisterDeclinedCharge(ChargeDay);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(membership.PaymentMissingSince, Is.Null);
            Assert.That(membership.PaymentDeadlinePassed(ChargeDay.AddDays(Membership.PaymentDeadlineDays)), Is.False);
        });
    }

    [Test]
    public void RegisterPayment_AfterTheLastTrainingDay_StillPaysTheDeclinedCharge()
    {
        // Arrange: the membership has ended, the fee of its last month is still unpaid
        Membership membership = CancelledMembership(new DateOnly(2026, 11, 28));
        membership.TryStartMonthlyCharge(ChargeDay);
        membership.RegisterDeclinedCharge(ChargeDay);

        // Act
        PaymentResult result = membership.RegisterPayment();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(PaymentResult.Paid));
            Assert.That(membership.StatusOn(new DateOnly(2027, 2, 1)), Is.EqualTo(MembershipStatus.Ended));
        });
    }

    [Test]
    public void RegisterPayment_WithTwoDeclinedChargesInTheNoticePeriod_IsPaidTwice()
    {
        // Arrange: notice given on 1 December before the run, so December and January are both charged
        Membership membership = CancelledMembership(ChargeDay);
        membership.TryStartMonthlyCharge(ChargeDay);
        membership.RegisterDeclinedCharge(ChargeDay);
        membership.TryStartMonthlyCharge(new DateOnly(2027, 1, 1));
        membership.RegisterDeclinedCharge(new DateOnly(2027, 1, 1));

        // Act
        PaymentResult[] results = [membership.RegisterPayment(), membership.RegisterPayment(), membership.RegisterPayment()];

        // Assert: one payment per month's fee
        Assert.That(results, Is.EqualTo(new[] { PaymentResult.Paid, PaymentResult.Paid, PaymentResult.NothingIsOwed }));
    }

    [Test]
    public void RegisterPayment_AfterCancellingWithPaymentMissing_IsPaidOnce()
    {
        // Arrange: the fee was declined first, and then the member gave notice
        var membership = Membership.Start(Guid.NewGuid(), Joined);
        membership.Cancel(new DateOnly(2026, 11, 28));

        // Act
        PaymentResult first = membership.RegisterPayment();
        PaymentResult second = membership.RegisterPayment();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(first, Is.EqualTo(PaymentResult.Paid));
            Assert.That(second, Is.EqualTo(PaymentResult.NothingIsOwed));
            Assert.That(membership.Status, Is.EqualTo(MembershipStatus.Cancelled));
        });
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
