using System.Text;
using BookingService.Application;
using BookingService.Domain;
using FitLife.Contracts.Testing;
using FitLife.Messaging;
using FitLife.Messaging.Events;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Moq;
using ReservationCancelledEvent = FitLife.Messaging.Events.ReservationCancelled;
using ReservationMadeEvent = FitLife.Messaging.Events.ReservationMade;

namespace BookingService.Tests.Application;

/// <summary>A paused membership frees the member's seats and waitlist entries inside the pause period (#243).</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // fresh mocks for every test, so no call counts carry over
public sealed class MembershipPausedSubscriberTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly PausedFrom = new(2026, 12, 1);
    private static readonly DateOnly PausedTo = new(2026, 12, 7);

    private readonly FakeTimeProvider _clock = new(Now);
    private readonly Mock<IClassSessionRepository> _classSessions = new();
    private readonly SavedEvents _events = new();
    private readonly Guid _memberId = Guid.NewGuid();

    [SetUp]
    public void EverySaveSucceeds()
    {
        _events.Record(_classSessions);
    }

    [Test]
    public async Task HandleAsync_ForAPause_CancelsOnlyClassSessionsThatStartInsideThePeriod()
    {
        // Arrange: the day before, the first day (00:30 Danish time, still 30 Nov in UTC), the last day (23:30 Danish
        // time) and the day after the period (00:30 Danish time, still 7 Dec in UTC); a class session's day is the Danish
        // date of its start (#1296)
        ClassSession dayBefore = ReservedBy(_memberId, new DateTimeOffset(2026, 11, 30, 18, 0, 0, TimeSpan.Zero));
        ClassSession firstDay = ReservedBy(_memberId, new DateTimeOffset(2026, 11, 30, 23, 30, 0, TimeSpan.Zero));
        ClassSession lastDay = ReservedBy(_memberId, new DateTimeOffset(2026, 12, 7, 22, 30, 0, TimeSpan.Zero));
        ClassSession dayAfter = ReservedBy(_memberId, new DateTimeOffset(2026, 12, 7, 23, 30, 0, TimeSpan.Zero));
        TheMembersClassSessionsAre(dayBefore, firstDay, lastDay, dayAfter);

        // Act
        await Subscriber().HandleAsync(Paused(), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(firstDay.Reservations, Is.Empty);
            Assert.That(lastDay.Reservations, Is.Empty);
            Assert.That(dayBefore.Reservations.Select(reservation => reservation.MemberId), Is.EqualTo(new[] { _memberId }));
            Assert.That(dayAfter.Reservations.Select(reservation => reservation.MemberId), Is.EqualTo(new[] { _memberId }));
            _classSessions.Verify(repository => repository.SaveAsync(firstDay, It.IsAny<IReadOnlyList<PendingEvent>>(), It.IsAny<CancellationToken>()), Times.Once);
            _classSessions.Verify(repository => repository.SaveAsync(lastDay, It.IsAny<IReadOnlyList<PendingEvent>>(), It.IsAny<CancellationToken>()), Times.Once);
            _classSessions.Verify(repository => repository.SaveAsync(It.IsAny<ClassSession>(), It.IsAny<IReadOnlyList<PendingEvent>>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
        });
    }

    [Test]
    public async Task HandleAsync_ForAWaitlistEntryInsideThePeriod_RemovesIt()
    {
        // Arrange
        ClassSession classSession = ReservedBy(Guid.NewGuid(), new DateTimeOffset(2026, 12, 3, 18, 0, 0, TimeSpan.Zero));
        classSession.JoinWaitlist(_memberId, _clock);
        TheMembersClassSessionsAre(classSession);

        // Act
        await Subscriber().HandleAsync(Paused(), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(classSession.Waitlist, Is.Empty);
            _classSessions.Verify(repository => repository.SaveAsync(classSession, It.IsAny<IReadOnlyList<PendingEvent>>(), It.IsAny<CancellationToken>()), Times.Once);
        });
    }

    [Test]
    public async Task HandleAsync_AFreedSeat_PublishesTheCancelNotLateAndTheSeatTheFirstWaitlistEntryGot()
    {
        // Arrange
        var waitingMemberId = Guid.NewGuid();
        ClassSession classSession = ReservedBy(_memberId, new DateTimeOffset(2026, 12, 3, 18, 0, 0, TimeSpan.Zero));
        classSession.JoinWaitlist(waitingMemberId, _clock);
        Guid cancelledReservationId = classSession.Reservations.Single().Id;
        TheMembersClassSessionsAre(classSession);

        // Act
        await Subscriber().HandleAsync(Paused(), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(
            _events.Events,
            Is.EqualTo(new object[]
            {
                new ReservationCancelledEvent(cancelledReservationId.ToString(), classSession.Id.ToString(), _memberId.ToString(), classSession.StartTime, IsLateCancellation: false),
                new ReservationMadeEvent(classSession.Reservations.Single().Id.ToString(), classSession.Id.ToString(), waitingMemberId.ToString(), classSession.StartTime, IsFromWaitlist: true),
            }));
    }

    [Test]
    public async Task HandleAsync_TheSameEventTwice_CancelsAndPublishesOnce()
    {
        // Arrange: a redelivery finds the same class session, now without the member's seat
        ClassSession classSession = ReservedBy(_memberId, new DateTimeOffset(2026, 12, 3, 18, 0, 0, TimeSpan.Zero));
        TheMembersClassSessionsAre(classSession);
        MembershipPausedSubscriber subscriber = Subscriber();
        await subscriber.HandleAsync(Paused(), CancellationToken.None).ConfigureAwait(false);

        // Act
        await subscriber.HandleAsync(Paused(), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            _classSessions.Verify(repository => repository.SaveAsync(It.IsAny<ClassSession>(), It.IsAny<IReadOnlyList<PendingEvent>>(), It.IsAny<CancellationToken>()), Times.Once);
            Assert.That(_events.Events, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void HandleAsync_WhenTheSaveFails_Throws()
    {
        // Arrange: the message is then tried again (#257), and the redelivery finds the seat still there
        ClassSession classSession = ReservedBy(_memberId, new DateTimeOffset(2026, 12, 3, 18, 0, 0, TimeSpan.Zero));
        TheMembersClassSessionsAre(classSession);
        _classSessions.Setup(repository => repository.SaveAsync(classSession, It.IsAny<IReadOnlyList<PendingEvent>>(), It.IsAny<CancellationToken>())).ThrowsAsync(new ConcurrencyConflictException());

        // Act & Assert
        Assert.Multiple(() =>
        {
            Assert.That(() => Subscriber().HandleAsync(Paused(), CancellationToken.None), Throws.TypeOf<ConcurrencyConflictException>());
            Assert.That(_events.Events, Is.Empty);
        });
    }

    [Test]
    public async Task HandleAsync_TheSchemaExample_IsRead()
    {
        // Arrange: the example's memberId is not one of Membership's ids (a Guid), so there is nothing of the member's to free
        MembershipPaused example = EventJson.Deserialize<MembershipPaused>(Encoding.UTF8.GetBytes(EventSchemas.Example("membership-paused")));

        // Act
        await Subscriber().HandleAsync(example, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That((example.From, example.To), Is.EqualTo((new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31))));
            _classSessions.Verify(repository => repository.SaveAsync(It.IsAny<ClassSession>(), It.IsAny<IReadOnlyList<PendingEvent>>(), It.IsAny<CancellationToken>()), Times.Never);
        });
    }

    private MembershipPaused Paused()
    {
        return new MembershipPaused(_memberId.ToString(), PausedFrom, PausedTo);
    }

    private void TheMembersClassSessionsAre(params ClassSession[] classSessions)
    {
        _classSessions.Setup(repository => repository.GetUpcomingForMemberAsync(_memberId, Now, It.IsAny<CancellationToken>())).ReturnsAsync(classSessions);
    }

    private ClassSession ReservedBy(Guid memberId, DateTimeOffset startTime)
    {
        var classSession = new ClassSession(Guid.NewGuid(), new Capacity(1), startTime, new ClassSessionDetails(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(60)));
        classSession.Reserve(memberId, _clock);
        return classSession;
    }

    private MembershipPausedSubscriber Subscriber()
    {
        return new MembershipPausedSubscriber(
            _classSessions.Object,
            _clock,
            NullLogger<MembershipPausedSubscriber>.Instance);
    }
}
