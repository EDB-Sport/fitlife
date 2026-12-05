using System.Globalization;
using MembershipService.Domain;

namespace MembershipService.Tests;

/// <summary>
/// The right to book (#913, the group's decision in #203): Aktiv, and Opsagt until the membership ends after the last training
/// day, but not while it owes a fee or inside its pause period. Not with Betaling mangler, not in a pause period, not once
/// Afsluttet. The API's <c>isActive</c> answers it.
/// </summary>
public sealed class MembershipMayBookTests
{
    private static readonly DateOnly Today = new(2026, 11, 24);

    [TestCase("2026-11-24")]
    [TestCase("2026-12-31")]
    public void MayBookOn_AfterCancelling_UntilAndOnTheLastTrainingDay_IsTrue(string day)
    {
        // Arrange: notice on 24 November, last training day 31 December; Opsagt keeps the right to book (#913, #203)
        Membership membership = ActiveMembership();
        membership.Cancel(Today);

        // Act
        bool mayBook = membership.MayBookOn(DateOnly.Parse(day, CultureInfo.InvariantCulture));

        // Assert
        Assert.That(mayBook, Is.True);
    }

    [Test]
    public void MayBookOn_TheDayAfterTheLastTrainingDay_IsFalse()
    {
        // Arrange: Afsluttet from 1 January
        Membership membership = ActiveMembership();
        membership.Cancel(Today);

        // Act
        bool mayBook = membership.MayBookOn(new DateOnly(2027, 1, 1));

        // Assert
        Assert.That(mayBook, Is.False);
    }

    [Test]
    public void MayBookOn_ActiveMembership_IsTrue()
    {
        // Act
        bool mayBook = ActiveMembership().MayBookOn(Today);

        // Assert
        Assert.That(mayBook, Is.True);
    }

    [Test]
    public void MayBookOn_WithPaymentMissingOrInAPause_IsFalse()
    {
        // Arrange
        var paymentMissing = Membership.Start(Guid.NewGuid(), Today);
        Membership paused = ActiveMembership();
        paused.RestorePausePeriod(Today, Today.AddDays(6)); // stored before #1108

        // Act & Assert
        Assert.Multiple(() =>
        {
            Assert.That(paymentMissing.MayBookOn(Today), Is.False);
            Assert.That(paused.MayBookOn(Today), Is.False);
        });
    }

    [Test]
    public void MayBookOn_AfterCancellingWithPaymentMissing_IsFalseUntilPaid()
    {
        // Arrange: joined without paying, then gave notice; the missing fee is still owed (#920), so no right to book
        var membership = Membership.Start(Guid.NewGuid(), Today);
        membership.Cancel(Today);

        // Act
        bool beforePaying = membership.MayBookOn(Today);
        membership.RegisterPayment();
        bool afterPaying = membership.MayBookOn(Today);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(beforePaying, Is.False);
            Assert.That(afterPaying, Is.True);
        });
    }

    [Test]
    public void MayBookOn_AfterADeclinedChargeWhileCancelled_IsFalse()
    {
        // Arrange: Opsagt, then December's fee is declined; it is owed (#920)
        Membership membership = ActiveMembership();
        membership.Cancel(Today);
        membership.RegisterDeclinedCharge(new DateOnly(2026, 12, 1));

        // Act
        bool mayBook = membership.MayBookOn(new DateOnly(2026, 12, 2));

        // Assert
        Assert.That(mayBook, Is.False);
    }

    [Test]
    public void MayBookOn_AfterPausingThenCancelling_IsFalseInsideThePause()
    {
        // Arrange: a pause from 1 to 7 December, stored before #1108, then notice; the last training day is 31 December
        Membership membership = ActiveMembership();
        membership.RestorePausePeriod(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 7));
        membership.Cancel(Today);

        // Act & Assert
        Assert.Multiple(() =>
        {
            Assert.That(membership.MayBookOn(new DateOnly(2026, 12, 1)), Is.False);
            Assert.That(membership.MayBookOn(new DateOnly(2026, 12, 7)), Is.False);
            Assert.That(membership.MayBookOn(new DateOnly(2026, 12, 8)), Is.True);
        });
    }

    private static Membership ActiveMembership()
    {
        var membership = Membership.Start(Guid.NewGuid(), Today);
        membership.MarkPaid();
        return membership;
    }
}
