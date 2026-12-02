using MembershipService.Domain;

namespace MembershipService.Tests.Domain;

/// <summary>
/// Betalingsfrist overskredet (#863, #754 option 1): a membership that has been Betaling mangler for 7 days is announced once.
/// Day N is N days after the day payment went missing.
/// </summary>
public sealed class MembershipPaymentDeadlineTests
{
    private static readonly DateOnly Joined = new(2026, 11, 2);
    private static readonly DateOnly Declined = new(2026, 12, 1);

    [Test]
    public void Start_StoresTheDayPaymentWentMissing()
    {
        // Act
        var membership = Membership.Start(Guid.NewGuid(), Joined);

        // Assert
        Assert.That(membership.PaymentMissingSince, Is.EqualTo(Joined));
    }

    [Test]
    public void RegisterDeclinedCharge_StoresTheDayPaymentWentMissing()
    {
        // Arrange
        Membership membership = Active();

        // Act
        membership.RegisterDeclinedCharge(Declined);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(membership.Status, Is.EqualTo(MembershipStatus.PaymentMissing));
            Assert.That(membership.PaymentMissingSince, Is.EqualTo(Declined));
        });
    }

    [Test]
    public void PaymentDeadlinePassed_OnDaySix_IsFalse()
    {
        // Arrange
        Membership membership = DeclinedOn(Declined);

        // Act
        bool passed = membership.PaymentDeadlinePassed(Declined.AddDays(6));

        // Assert
        Assert.That(passed, Is.False);
    }

    [Test]
    public void PaymentDeadlinePassed_OnDaySeven_IsTrue()
    {
        // Arrange
        Membership membership = DeclinedOn(Declined);

        // Act
        bool passed = membership.PaymentDeadlinePassed(Declined.AddDays(7));

        // Assert
        Assert.That(passed, Is.True);
    }

    [Test]
    public void PaymentDeadlinePassed_ForAnActiveMembership_IsFalse()
    {
        // Arrange
        Membership membership = Active();

        // Act
        bool passed = membership.PaymentDeadlinePassed(Joined.AddDays(30));

        // Assert
        Assert.That(passed, Is.False);
    }

    [Test]
    public void RegisterPayment_ClearsTheDayPaymentWentMissing()
    {
        // Arrange
        Membership membership = DeclinedOn(Declined);

        // Act
        membership.RegisterPayment();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(membership.PaymentMissingSince, Is.Null);
            Assert.That(membership.PaymentDeadlinePassed(Declined.AddDays(30)), Is.False);
        });
    }

    [Test]
    public void CheckPaymentDeadline_OnDaySevenTwice_AnnouncesOnce()
    {
        // Arrange
        Membership membership = DeclinedOn(Declined);
        DateOnly daySeven = Declined.AddDays(7);
        PaymentDeadlineCheck first = membership.CheckPaymentDeadline(daySeven);

        // Act
        PaymentDeadlineCheck second = membership.CheckPaymentDeadline(daySeven);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(first, Is.EqualTo(PaymentDeadlineCheck.Passed));
            Assert.That(second, Is.EqualTo(PaymentDeadlineCheck.Nothing));
            Assert.That(membership.PaymentDeadlineAnnounced, Is.True);
        });
    }

    [Test]
    public void CheckPaymentDeadline_BeforeDaySeven_AnnouncesNothing()
    {
        // Arrange
        Membership membership = DeclinedOn(Declined);

        // Act
        PaymentDeadlineCheck check = membership.CheckPaymentDeadline(Declined.AddDays(6));

        // Assert
        Assert.That((check, membership.PaymentDeadlineAnnounced), Is.EqualTo((PaymentDeadlineCheck.Nothing, false)));
    }

    [Test]
    public void CheckPaymentDeadline_StoredBeforeTheDayWasKept_RecordsTodayAndAnnouncesNothing()
    {
        // Arrange: Betaling mangler stored before #863, so without the day; it counts from the day it is next checked
        var membership = Membership.Restore(Guid.NewGuid(), Guid.NewGuid(), MembershipType.Standard, MembershipStatus.PaymentMissing, Joined);
        DateOnly today = Joined.AddDays(40);

        // Act
        PaymentDeadlineCheck check = membership.CheckPaymentDeadline(today);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(check, Is.EqualTo(PaymentDeadlineCheck.DayRecorded));
            Assert.That(membership.PaymentMissingSince, Is.EqualTo(today));
            Assert.That(membership.PaymentDeadlineAnnounced, Is.False);
        });
    }

    [Test]
    public void RegisterPayment_AfterTheAnnouncement_AllowsTheNextDeadlineToBeAnnounced()
    {
        // Arrange: paid after the announcement, declined again a month later
        Membership membership = DeclinedOn(Declined);
        membership.CheckPaymentDeadline(Declined.AddDays(7));
        membership.RegisterPayment();
        DateOnly declinedAgain = Declined.AddMonths(1);
        membership.RegisterDeclinedCharge(declinedAgain);

        // Act
        PaymentDeadlineCheck check = membership.CheckPaymentDeadline(declinedAgain.AddDays(7));

        // Assert
        Assert.That(check, Is.EqualTo(PaymentDeadlineCheck.Passed));
    }

    [Test]
    public void PaymentDeadline_WithPaymentMissing_IsSevenDaysAfterThePaymentWentMissing()
    {
        // Arrange: Betalingsfrist (#1023)
        Membership membership = DeclinedOn(Declined);

        // Act
        DateOnly? deadline = membership.PaymentDeadline;

        // Assert
        Assert.That(deadline, Is.EqualTo(Declined.AddDays(7)));
    }

    [Test]
    public void PaymentDeadline_ForAnActiveMembership_IsNull()
    {
        // Arrange
        Membership membership = Active();

        // Act
        DateOnly? deadline = membership.PaymentDeadline;

        // Assert
        Assert.That(deadline, Is.Null);
    }

    private static Membership Active()
    {
        var membership = Membership.Start(Guid.NewGuid(), Joined);
        membership.MarkPaid();
        return membership;
    }

    private static Membership DeclinedOn(DateOnly day)
    {
        Membership membership = Active();
        membership.RegisterDeclinedCharge(day);
        return membership;
    }
}
