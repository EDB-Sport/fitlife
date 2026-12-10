using MembershipService.Domain;

namespace MembershipService.Tests;

/// <summary>
/// Betaling i gang (#946): one payment of a missing fee at a time. A started payment is marked on the membership, so a second
/// request that reads it isn't charged; the mark lasts <see cref="Membership.PaymentStartedFor"/>, so a payment that never
/// finished doesn't block the member for good.
/// </summary>
public sealed class MembershipPaymentStartTests
{
    private static readonly DateOnly Joined = new(2026, 11, 24);
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);

    [Test]
    public void StartPayment_WhenAFeeIsOwed_IsStartedAndMarked()
    {
        // Arrange
        var membership = Membership.Start(Guid.NewGuid(), Joined);

        // Act
        PaymentStart start = membership.StartPayment(Now);

        // Assert
        Assert.That(start, Is.EqualTo(PaymentStart.Started));
        Assert.That(membership.PaymentStartedAt, Is.EqualTo(Now));
    }

    [Test]
    public void StartPayment_WhenNothingIsOwed_IsNothingIsOwedAndUnmarked()
    {
        // Arrange
        var membership = Membership.Start(Guid.NewGuid(), Joined);
        membership.MarkPaid();

        // Act
        PaymentStart start = membership.StartPayment(Now);

        // Assert
        Assert.That(start, Is.EqualTo(PaymentStart.NothingIsOwed));
        Assert.That(membership.PaymentStartedAt, Is.Null);
    }

    [Test]
    public void StartPayment_WhileAnotherIsStarted_IsPaymentInProgress()
    {
        // Arrange
        var membership = Membership.Start(Guid.NewGuid(), Joined);
        membership.StartPayment(Now);

        // Act
        PaymentStart start = membership.StartPayment(Now + Membership.PaymentStartedFor - TimeSpan.FromSeconds(1));

        // Assert
        Assert.That(start, Is.EqualTo(PaymentStart.PaymentInProgress));
        Assert.That(membership.PaymentStartedAt, Is.EqualTo(Now));
    }

    [Test]
    public void StartPayment_OnceTheMarkHasExpired_IsStartedAgain()
    {
        // Arrange: the first request stopped without an answer from the provider
        var membership = Membership.Start(Guid.NewGuid(), Joined);
        membership.StartPayment(Now);
        DateTimeOffset later = Now + Membership.PaymentStartedFor;

        // Act
        PaymentStart start = membership.StartPayment(later);

        // Assert
        Assert.That(start, Is.EqualTo(PaymentStart.Started));
        Assert.That(membership.PaymentStartedAt, Is.EqualTo(later));
    }

    [Test]
    public void RegisterPayment_AfterStartingIt_RemovesTheMark()
    {
        // Arrange
        var membership = Membership.Start(Guid.NewGuid(), Joined);
        membership.StartPayment(Now);

        // Act
        membership.RegisterPayment();

        // Assert
        Assert.That(membership.PaymentStartedAt, Is.Null);
    }

    [Test]
    public void EndPaymentAttempt_AfterADeclinedCharge_RemovesTheMarkAndKeepsTheFeeOwed()
    {
        // Arrange
        var membership = Membership.Start(Guid.NewGuid(), Joined);
        membership.StartPayment(Now);

        // Act
        membership.EndPaymentAttempt();

        // Assert
        Assert.That(membership.PaymentStartedAt, Is.Null);
        Assert.That(membership.OwesFee, Is.True);
    }
}
