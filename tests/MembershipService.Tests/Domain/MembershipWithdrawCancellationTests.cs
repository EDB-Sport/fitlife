using MembershipService.Domain;

namespace MembershipService.Tests.Domain;

/// <summary>
/// Opsigelse trukket tilbage (#1289, Lucas's decision in #1228, option 1): a member takes back the cancellation up to and
/// including the last training day. Opsagt becomes Aktiv again, and a cancelled Betaling mangler becomes Betaling mangler
/// again with its missing fee and payment deadline.
/// </summary>
public sealed class MembershipWithdrawCancellationTests
{
    private static readonly DateOnly Joined = new(2026, 11, 2);
    private static readonly DateOnly CancelledOn = new(2026, 11, 24);
    private static readonly DateOnly LastTrainingDay = new(2026, 12, 31);

    [Test]
    public void WithdrawCancellation_OnTheLastTrainingDay_MakesTheMembershipActiveAgain()
    {
        // Arrange
        Membership membership = Active();
        membership.Cancel(CancelledOn);

        // Act
        WithdrawCancellationResult result = membership.WithdrawCancellation(LastTrainingDay);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(WithdrawCancellationResult.CancellationWithdrawn));
            Assert.That(membership.Status, Is.EqualTo(MembershipStatus.Active));
            Assert.That(membership.LastTrainingDay, Is.Null);
            Assert.That(membership.StatusOn(LastTrainingDay.AddDays(1)), Is.EqualTo(MembershipStatus.Active));
            Assert.That(membership.MayBookOn(LastTrainingDay.AddDays(1)), Is.True);
        });
    }

    [Test]
    public void WithdrawCancellation_TheDayAfterTheLastTrainingDay_IsRejected()
    {
        // Arrange
        Membership membership = Active();
        membership.Cancel(CancelledOn);

        // Act
        WithdrawCancellationResult result = membership.WithdrawCancellation(LastTrainingDay.AddDays(1));

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(WithdrawCancellationResult.LastTrainingDayPassed));
            Assert.That(membership.Status, Is.EqualTo(MembershipStatus.Cancelled));
            Assert.That(membership.LastTrainingDay, Is.EqualTo(LastTrainingDay));
        });
    }

    [Test]
    public void WithdrawCancellation_WithoutACancellation_IsRejected()
    {
        // Arrange
        Membership membership = Active();

        // Act
        WithdrawCancellationResult result = membership.WithdrawCancellation(CancelledOn);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(WithdrawCancellationResult.NoCancellationToWithdraw));
            Assert.That(membership.Status, Is.EqualTo(MembershipStatus.Active));
        });
    }

    [Test]
    public void WithdrawCancellation_WithPaymentMissing_IsPaymentMissingAgainWithItsFeeAndDeadline()
    {
        // Arrange: joined without paying, so payment has been missing since the day it started
        var membership = Membership.Start(Guid.NewGuid(), Joined);
        DateOnly? deadline = membership.PaymentDeadline;
        membership.Cancel(CancelledOn);

        // Act
        WithdrawCancellationResult result = membership.WithdrawCancellation(CancelledOn);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(WithdrawCancellationResult.CancellationWithdrawn));
            Assert.That(membership.Status, Is.EqualTo(MembershipStatus.PaymentMissing));
            Assert.That(membership.LastTrainingDay, Is.Null);
            Assert.That(membership.OwesFee, Is.True);
            Assert.That(membership.OwedFees, Is.Zero);
            Assert.That(membership.PaymentMissingSince, Is.EqualTo(Joined));
            Assert.That(membership.PaymentDeadline, Is.EqualTo(deadline));
        });
    }

    [Test]
    public void WithdrawCancellation_WithPaymentMissing_IsPaidOnceAfterwards()
    {
        // Arrange
        var membership = Membership.Start(Guid.NewGuid(), Joined);
        membership.Cancel(CancelledOn);
        membership.WithdrawCancellation(CancelledOn);

        // Act
        PaymentResult paid = membership.RegisterPayment();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(paid, Is.EqualTo(PaymentResult.Paid));
            Assert.That(membership.Status, Is.EqualTo(MembershipStatus.Active));
            Assert.That(membership.OwesFee, Is.False);
        });
    }

    [Test]
    public void WithdrawCancellation_AfterTheStaffMembershipEnded_IsRejected()
    {
        // Arrange: an ended Personalemedlemskab is Afsluttet from that day (#1162)
        var membership = Membership.StartForStaff(Guid.NewGuid(), Joined);
        membership.EndStaffMembership(CancelledOn);

        // Act
        WithdrawCancellationResult result = membership.WithdrawCancellation(CancelledOn);

        // Assert
        Assert.That(result, Is.EqualTo(WithdrawCancellationResult.LastTrainingDayPassed));
    }

    private static Membership Active()
    {
        var membership = Membership.Start(Guid.NewGuid(), Joined);
        membership.MarkPaid();
        return membership;
    }
}
