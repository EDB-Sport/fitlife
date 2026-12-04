using FitLife.Contracts.Testing;
using FitLife.Messaging.Events;
using MembershipService.Application;
using MembershipService.Domain;
using Microsoft.Extensions.Time.Testing;

namespace MembershipService.Tests;

/// <summary>
/// Betalingsfrist overskredet (#863): every membership that has been Betaling mangler for 7 days is saved as announced, with
/// <see cref="PaymentDeadlinePassed"/> in the same save (#1032), once.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // fresh memberships and events for every test
public sealed class AnnouncePaymentDeadlinesHandlerTests
{
    private static readonly DateOnly Declined = new(2026, 12, 1);

    private readonly StoredMemberships _memberships = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 8, 0, 30, 0, TimeSpan.Zero)); // day 7

    [Test]
    public async Task HandleAsync_OnDaySeven_SavesPaymentDeadlinePassedWithTheAnnouncement()
    {
        // Arrange
        Guid memberId = GivenDeclinedOn(Declined);

        // Act
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert: one save stores both, so the announcement is never kept without its event (#1032)
        Assert.Multiple(() =>
        {
            Assert.That(_memberships.Saved.Events, Is.EqualTo(new object[] { new PaymentDeadlinePassed(memberId.ToString(), Declined, _clock.GetUtcNow()) }));
            Assert.That(_memberships.Get(memberId).PaymentDeadlineAnnounced, Is.True);
        });
    }

    [Test]
    public async Task HandleAsync_WhenAMembersSaveIsRefused_SkipsThatMemberAndAnnouncesTheNext()
    {
        // Arrange: the first member paid after it was read, so its save is refused (#945)
        Guid changed = GivenDeclinedOn(Declined);
        Guid next = GivenDeclinedOn(Declined);
        _memberships.RefuseSaves(changed, 1);

        // Act
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert: nothing announced for it now; the next run reads it again
        Assert.Multiple(() =>
        {
            Assert.That(_memberships.Saved.Events, Is.EqualTo(new object[] { new PaymentDeadlinePassed(next.ToString(), Declined, _clock.GetUtcNow()) }));
            Assert.That(_memberships.Get(changed).PaymentDeadlineAnnounced, Is.False);
        });
    }

    [Test]
    public async Task HandleAsync_TwiceOnTheSameDay_SavesTheEventOnce()
    {
        // Arrange
        GivenDeclinedOn(Declined);
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);

        // Act
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(_memberships.Saved.Events, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task HandleAsync_OnDaySix_SavesNoEvent()
    {
        // Arrange
        GivenDeclinedOn(Declined.AddDays(1));

        // Act
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(_memberships.Saved.Events, Is.Empty);
    }

    [Test]
    public async Task HandleAsync_AMembershipStoredWithoutTheDay_SavesTodayAndNoEvent()
    {
        // Arrange: Betaling mangler stored before #863
        var membership = Membership.Restore(Guid.NewGuid(), Guid.NewGuid(), MembershipType.Standard, MembershipStatus.PaymentMissing, new DateOnly(2026, 10, 1));
        _memberships.Put(membership);

        // Act
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_memberships.Get(membership.MemberId).PaymentMissingSince, Is.EqualTo(new DateOnly(2026, 12, 8)));
            Assert.That(_memberships.Saved.Events, Is.Empty);
        });
    }

    [Test]
    public async Task HandleAsync_OnDaySeven_SavesAnEventThatMatchesTheSchema()
    {
        // Arrange
        GivenDeclinedOn(Declined);
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);
        PendingEvent saved = _memberships.Saved.Pending.Single();

        // Act
        IReadOnlyList<string> errors = EventSchemas.Validate(saved.RoutingKey, saved.Body);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(saved.RoutingKey, Is.EqualTo(PaymentDeadlinePassed.RoutingKey));
            Assert.That(errors, Is.Empty);
        });
    }

    private Guid GivenDeclinedOn(DateOnly day)
    {
        var membership = Membership.Start(Guid.NewGuid(), new DateOnly(2026, 11, 2));
        membership.MarkPaid();
        membership.RegisterDeclinedCharge(day);
        _memberships.Put(membership);
        return membership.MemberId;
    }

    private AnnouncePaymentDeadlinesHandler Handler()
    {
        return new AnnouncePaymentDeadlinesHandler(_memberships, _clock);
    }
}
