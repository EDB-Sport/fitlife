using System.Linq.Expressions;
using FitLife.Contracts.Testing;
using FitLife.Messaging.Events;
using MembershipService.Application;
using MembershipService.Domain;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace MembershipService.Tests;

/// <summary>
/// The monthly charge (UC18, #753): on the first day of a month every membership that is Aktiv that day, or Opsagt up to its
/// last training day (#910), is charged once, and a declined charge leaves an Aktiv one with Betaling mangler.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // fresh memberships and mocks for every test
public sealed partial class ChargeMonthlyFeeHandlerTests
{
    private static readonly DateOnly Joined = new(2026, 11, 24);
    private static readonly Expression<Func<IPaymentProvider, Task<bool>>> AnyCharge =
        payments => payments.ChargeMembershipFeeAsync(It.IsAny<Guid>(), It.IsAny<decimal>(), It.IsAny<CancellationToken>());

    private readonly StoredMemberships _memberships = new();
    private readonly Mock<IPaymentProvider> _payments = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 1, 0, 30, 0, TimeSpan.Zero));

    public ChargeMonthlyFeeHandlerTests()
    {
        GivenTheProviderAnswers(paid: true);
    }

    [Test]
    public async Task ChargeMonthlyFee_WhenDeclined_MakesAnActiveMembershipPaymentMissing()
    {
        // Arrange
        Guid memberId = GivenAnActiveMembership();
        GivenTheProviderAnswers(paid: false);

        // Act
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(_memberships.Get(memberId).Status, Is.EqualTo(MembershipStatus.PaymentMissing));
    }

    [Test]
    public async Task ChargeMonthlyFee_WhenTheDeclinedChargeSaveIsRefused_ReadsAgainAndStoresIt()
    {
        // Arrange: the charge is stored, then another request saves the membership before the declined charge is (#945)
        Guid memberId = GivenAnActiveMembership();
        _payments.Setup(AnyCharge).Callback(() => _memberships.RefuseSaves(memberId, 1)).ReturnsAsync(false);

        // Act
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert: the provider has declined, so it is stored on a fresh copy, not lost
        Assert.That(_memberships.Get(memberId).Status, Is.EqualTo(MembershipStatus.PaymentMissing));
    }

    [Test]
    public async Task ChargeMonthlyFee_WhenAMembersFirstSaveIsRefused_SkipsThatMemberAndChargesTheNext()
    {
        // Arrange: the first member changed after it was read, so its charge month isn't stored (#945)
        Guid changed = GivenAnActiveMembership();
        Guid next = GivenAnActiveMembership();
        _memberships.RefuseSaves(changed, 1);

        // Act
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert: not charged now; the next run, an hour later, charges it
        VerifyCharges(changed, Times.Never());
        VerifyCharges(next, Times.Once());
        Assert.That(_memberships.Get(changed).LastCharge, Is.Null);
    }

    [Test]
    public async Task ChargeMonthlyFee_WhenPaid_KeepsTheMembershipActive()
    {
        // Arrange
        Guid memberId = GivenAnActiveMembership();

        // Act
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_memberships.Get(memberId).Status, Is.EqualTo(MembershipStatus.Active));
            Assert.That(_memberships.Get(memberId).LastCharge, Is.EqualTo(new MembershipCharge(new DateOnly(2026, 12, 1))));
        });
        VerifyCharges(memberId, Times.Once());
    }

    [Test]
    public async Task ChargeMonthlyFee_TwiceInTheSameMonth_ChargesOnce()
    {
        // Arrange: the first run, then the job runs again later that day, as after a restart
        Guid memberId = GivenAnActiveMembership();
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);
        _clock.Advance(TimeSpan.FromHours(5));

        // Act
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        _payments.Verify(payments => payments.ChargeMembershipFeeAsync(memberId, 350m, It.IsAny<CancellationToken>()), Times.Once());
    }

    [Test]
    public async Task ChargeMonthlyFee_WhenNotActiveOnTheChargeDay_ChargesNothing()
    {
        // Arrange: one membership with Betaling mangler, one paused over the charge day
        var unpaid = Membership.Start(Guid.NewGuid(), Joined);
        _memberships.Put(unpaid);
        Membership paused = ActiveMembership(Joined);
        paused.Pause(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), Joined);
        _memberships.Put(paused);

        // Act
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        _payments.Verify(AnyCharge, Times.Never());
    }

    [Test]
    public async Task ChargeMonthlyFee_ForACancelledMembershipInTheNoticePeriod_ChargesIt()
    {
        // Arrange
        Guid memberId = GivenACancelledMembership(new DateOnly(2026, 11, 28));

        // Act
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        _payments.Verify(payments => payments.ChargeMembershipFeeAsync(memberId, 350m, It.IsAny<CancellationToken>()), Times.Once());
    }

    [Test]
    public async Task ChargeMonthlyFee_AfterTheLastTrainingDay_ChargesNothing()
    {
        // Arrange: cancelled in October, so the last training day was 30 November
        GivenACancelledMembership(new DateOnly(2026, 10, 15));

        // Act
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        _payments.Verify(AnyCharge, Times.Never());
    }

    [Test]
    public async Task ChargeMonthlyFee_WhenACancelledMembershipIsDeclined_StaysCancelledAndSavesPaymentFailed()
    {
        // Arrange
        Guid memberId = GivenACancelledMembership(new DateOnly(2026, 11, 28));
        GivenTheProviderAnswers(paid: false);

        // Act
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_memberships.Get(memberId).Status, Is.EqualTo(MembershipStatus.Cancelled));
            Assert.That(_memberships.Saved.Events, Is.EqualTo(new object[] { new PaymentFailed(memberId.ToString(), _clock.GetUtcNow()) }));
        });
    }

    [Test]
    public async Task ChargeMonthlyFee_OnAnyOtherDayOfTheMonth_ChargesNothing()
    {
        // Arrange
        GivenAnActiveMembership();
        _clock.Advance(TimeSpan.FromDays(1));

        // Act
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        _payments.Verify(AnyCharge, Times.Never());
    }

    [Test]
    public async Task ChargeMonthlyFee_ForAMembershipThatStartedThatDay_ChargesNothing()
    {
        // Arrange: the member paid the first fee when joining today
        _memberships.Put(ActiveMembership(new DateOnly(2026, 12, 1)));

        // Act
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        _payments.Verify(AnyCharge, Times.Never());
    }

    [Test]
    public async Task ChargeMonthlyFee_InTheNextMonth_ChargesAgain()
    {
        // Arrange
        Guid memberId = GivenAnActiveMembership();
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);
        _clock.Advance(TimeSpan.FromDays(31));

        // Act
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        VerifyCharges(memberId, Times.Exactly(2));
        Assert.That(_memberships.Get(memberId).LastCharge, Is.EqualTo(new MembershipCharge(new DateOnly(2027, 1, 1))));
    }

    [Test]
    public async Task ChargeMonthlyFee_AfterADeclinedChargeIsPaidTheSameDay_DoesNotChargeAgain()
    {
        // Arrange: declined, then the member pays the missing fee (POST /members/me/payment), and the job runs again
        Guid memberId = GivenAnActiveMembership();
        GivenTheProviderAnswers(paid: false);
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);
        Membership membership = _memberships.Get(memberId);
        membership.RegisterPayment();
        _memberships.Put(membership);

        // Act
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        VerifyCharges(memberId, Times.Once());
        Assert.That(_memberships.Get(memberId).Status, Is.EqualTo(MembershipStatus.Active));
    }

    [Test]
    public async Task ChargeMonthlyFee_ForSeveralMembers_ChargesEachActiveOne()
    {
        // Arrange
        Guid first = GivenAnActiveMembership();
        _memberships.Put(Membership.Start(Guid.NewGuid(), Joined));
        Guid second = GivenAnActiveMembership();

        // Act
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        VerifyCharges(first, Times.Once());
        VerifyCharges(second, Times.Once());
        _payments.VerifyNoOtherCalls();
    }

    [Test]
    public async Task ChargeMonthlyFee_StoresTheChargedMonthBeforeTheCharge()
    {
        // Arrange: a job that stops during the charge must not charge the month again
        Guid memberId = GivenAnActiveMembership();
        MembershipCharge? storedDuringTheCharge = null;
        _payments.Setup(payments => payments.ChargeMembershipFeeAsync(memberId, 350m, It.IsAny<CancellationToken>()))
            .Callback(() => storedDuringTheCharge = _memberships.Get(memberId).LastCharge)
            .ReturnsAsync(true);

        // Act
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(storedDuringTheCharge, Is.EqualTo(new MembershipCharge(new DateOnly(2026, 12, 1))));
    }

    [Test]
    public async Task ChargeMonthlyFee_WhenTheMemberPausesDuringADeclinedCharge_KeepsThePause()
    {
        // Arrange: the provider takes up to 10 seconds, and the member's own request saves meanwhile
        Guid memberId = GivenAnActiveMembership();
        _payments.Setup(payments => payments.ChargeMembershipFeeAsync(memberId, 350m, It.IsAny<CancellationToken>()))
            .Callback(() =>
            {
                Membership membership = _memberships.Get(memberId);
                membership.Pause(new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31), new DateOnly(2026, 12, 1));
                _memberships.Put(membership);
            })
            .ReturnsAsync(false);

        // Act
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_memberships.Get(memberId).PausedFrom, Is.EqualTo(new DateOnly(2027, 1, 1)));
            Assert.That(_memberships.Get(memberId).Status, Is.EqualTo(MembershipStatus.PaymentMissing));
        });
    }

    [Test]
    public async Task ChargeMonthlyFee_WhenDeclined_SavesPaymentFailedWithTheDeclinedCharge()
    {
        // Arrange: #1032, the event is stored in the save that stores Betaling mangler, and the job publishes it
        Guid memberId = GivenAnActiveMembership();
        GivenTheProviderAnswers(paid: false);

        // Act
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_memberships.Saved.Events, Is.EqualTo(new object[] { new PaymentFailed(memberId.ToString(), _clock.GetUtcNow()) }));
            Assert.That(_memberships.Get(memberId).Status, Is.EqualTo(MembershipStatus.PaymentMissing));
        });
    }

    [Test]
    public async Task ChargeMonthlyFee_WhenTheDeclinedChargeSaveIsRefusedOnce_SavesPaymentFailedOnce()
    {
        // Arrange: the save after the charge is refused once and made again on a fresh copy (#945); the refused one kept nothing
        Guid memberId = GivenAnActiveMembership();
        GivenTheProviderAnswers(paid: false);
        _payments.Setup(payments => payments.ChargeMembershipFeeAsync(memberId, 350m, CancellationToken.None))
            .Callback(() => _memberships.RefuseSaves(memberId, 1))
            .ReturnsAsync(false);

        // Act
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(_memberships.Saved.Events, Is.EqualTo(new object[] { new PaymentFailed(memberId.ToString(), _clock.GetUtcNow()) }));
    }

    [Test]
    public async Task ChargeMonthlyFee_WhenDeclined_SavesAnEventThatMatchesTheSchema()
    {
        // Arrange
        GivenAnActiveMembership();
        GivenTheProviderAnswers(paid: false);
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);
        PendingEvent saved = _memberships.Saved.Pending.Single();

        // Act
        IReadOnlyList<string> errors = EventSchemas.Validate(saved.RoutingKey, saved.Body);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(saved.RoutingKey, Is.EqualTo(PaymentFailed.RoutingKey));
            Assert.That(errors, Is.Empty);
        });
    }

    [Test]
    public async Task ChargeMonthlyFee_WhenPaid_SavesNoEvent()
    {
        // Arrange
        GivenAnActiveMembership();

        // Act
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(_memberships.Saved.Events, Is.Empty);
    }

    [Test]
    public async Task ChargeMonthlyFee_WhenTheJobStopsDuringTheCharge_StillStoresTheDeclinedCharge()
    {
        // Arrange: the service shuts down after the provider has taken the request
        Guid memberId = GivenAnActiveMembership();
        using var stopping = new CancellationTokenSource();
        _payments.Setup(payments => payments.ChargeMembershipFeeAsync(memberId, 350m, CancellationToken.None))
            .Callback(stopping.Cancel)
            .ReturnsAsync(false);

        // Act
        await Handler().HandleAsync(stopping.Token).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_memberships.Get(memberId).Status, Is.EqualTo(MembershipStatus.PaymentMissing));
            Assert.That(_memberships.Saved.Events, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task ChargeMonthlyFee_WhenTheJobStopsBetweenTwoMembers_ChargesNoMore()
    {
        // Arrange
        Guid first = GivenAnActiveMembership();
        Guid second = GivenAnActiveMembership();
        using var stopping = new CancellationTokenSource();
        _payments.Setup(payments => payments.ChargeMembershipFeeAsync(It.IsAny<Guid>(), 350m, It.IsAny<CancellationToken>()))
            .Callback(stopping.Cancel)
            .ReturnsAsync(true);

        // Act
        Func<Task> act = () => Handler().HandleAsync(stopping.Token);

        // Assert
        await Assert.ThatAsync(act, Throws.InstanceOf<OperationCanceledException>()).ConfigureAwait(false);
        _payments.Verify(payments => payments.ChargeMembershipFeeAsync(It.IsAny<Guid>(), 350m, It.IsAny<CancellationToken>()), Times.Once());
        Assert.That(new[] { _memberships.Get(first).LastCharge, _memberships.Get(second).LastCharge }, Has.Exactly(1).Null);
    }

    private ChargeMonthlyFeeHandler Handler()
    {
        return new ChargeMonthlyFeeHandler(
            _memberships,
            new MembershipFee(_payments.Object, Options.Create(new MembershipFeeSettings { MonthlyFeeDkk = 350m })),
            _clock);
    }

    private static Membership ActiveMembership(DateOnly startDate)
    {
        var membership = Membership.Start(Guid.NewGuid(), startDate);
        membership.MarkPaid();
        return membership;
    }

    private Guid GivenAnActiveMembership()
    {
        Membership membership = ActiveMembership(Joined);
        _memberships.Put(membership);
        return membership.MemberId;
    }

    private Guid GivenACancelledMembership(DateOnly cancelledOn)
    {
        Membership membership = ActiveMembership(new DateOnly(2026, 9, 1));
        membership.Cancel(cancelledOn);
        _memberships.Put(membership);
        return membership.MemberId;
    }

    private void GivenTheProviderAnswers(bool paid)
    {
        _payments.Setup(payments => payments.ChargeMembershipFeeAsync(It.IsAny<Guid>(), 350m, It.IsAny<CancellationToken>())).ReturnsAsync(paid);
    }

    private void VerifyCharges(Guid memberId, Times times)
    {
        _payments.Verify(payments => payments.ChargeMembershipFeeAsync(memberId, 350m, It.IsAny<CancellationToken>()), times);
    }
}
