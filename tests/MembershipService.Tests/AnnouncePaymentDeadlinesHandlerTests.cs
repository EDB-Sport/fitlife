using System.Text;
using FitLife.Contracts.Testing;
using FitLife.Messaging;
using FitLife.Messaging.Events;
using MembershipService.Application;
using MembershipService.Domain;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace MembershipService.Tests;

/// <summary>
/// Betalingsfrist overskredet (#863): every membership that has been Betaling mangler for 7 days is saved as announced, then
/// <see cref="PaymentDeadlinePassed"/> is published, once.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // fresh memberships and events for every test
public sealed class AnnouncePaymentDeadlinesHandlerTests
{
    private static readonly DateOnly Declined = new(2026, 12, 1);

    private readonly StoredMemberships _memberships = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 8, 0, 30, 0, TimeSpan.Zero)); // day 7
    private readonly RecordingEventPublisher _events = new();

    [Test]
    public async Task HandleAsync_OnDaySeven_SavesThenPublishesPaymentDeadlinePassed()
    {
        // Arrange
        Guid memberId = GivenDeclinedOn(Declined);
        bool? announcedWhenPublished = null;
        _events.OnPublish = () => announcedWhenPublished = _memberships.Get(memberId).PaymentDeadlineAnnounced;

        // Act
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_events.Published, Is.EqualTo(new object[] { new PaymentDeadlinePassed(memberId.ToString(), Declined, _clock.GetUtcNow()) }));
            Assert.That(announcedWhenPublished, Is.True, "saved before it is published");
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
            Assert.That(_events.Published, Is.EqualTo(new object[] { new PaymentDeadlinePassed(next.ToString(), Declined, _clock.GetUtcNow()) }));
            Assert.That(_memberships.Get(changed).PaymentDeadlineAnnounced, Is.False);
        });
    }

    [Test]
    public async Task HandleAsync_TwiceOnTheSameDay_PublishesOnce()
    {
        // Arrange
        GivenDeclinedOn(Declined);
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);

        // Act
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(_events.Published, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task HandleAsync_OnDaySix_PublishesNothing()
    {
        // Arrange
        GivenDeclinedOn(Declined.AddDays(1));

        // Act
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(_events.Published, Is.Empty);
    }

    [Test]
    public async Task HandleAsync_AMembershipStoredWithoutTheDay_SavesTodayAndPublishesNothing()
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
            Assert.That(_events.Published, Is.Empty);
        });
    }

    [Test]
    public async Task HandleAsync_OnDaySeven_PublishesAnEventThatMatchesTheSchema()
    {
        // Arrange
        GivenDeclinedOn(Declined);
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);
        var published = (PaymentDeadlinePassed)_events.Published.Single();

        // Act
        IReadOnlyList<string> errors = EventSchemas.Validate(PaymentDeadlinePassed.RoutingKey, Encoding.UTF8.GetString(EventJson.Serialize(published)));

        // Assert
        Assert.That(errors, Is.Empty);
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
        return new AnnouncePaymentDeadlinesHandler(_memberships, _clock, new MembershipEventPublisher(_events, NullLogger<MembershipEventPublisher>.Instance));
    }
}
