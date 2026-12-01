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

/// <summary>A cancelled membership frees the member's seats and waitlist entries after the last training day (#244).</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // fresh mocks for every test, so no call counts carry over
public sealed class MembershipCancelledSubscriberTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly LastTrainingDay = new(2026, 12, 7);

    private readonly FakeTimeProvider _clock = new(Now);
    private readonly Mock<IClassSessionRepository> _classSessions = new();
    private readonly RecordingEventPublisher _events = new();
    private readonly Guid _memberId = Guid.NewGuid();

    [SetUp]
    public void EverySaveSucceeds()
    {
        _classSessions.Setup(repository => repository.SaveAsync(It.IsAny<ClassSession>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
    }

    [Test]
    public async Task HandleAsync_ForACancelledMembership_CancelsOnlyClassSessionsThatStartAfterTheLastTrainingDay()
    {
        // Arrange: before the last training day, the day after it, and a waitlist entry a week later
        ClassSession before = ReservedBy(_memberId, new DateTimeOffset(2026, 12, 3, 18, 0, 0, TimeSpan.Zero));
        ClassSession dayAfter = ReservedBy(_memberId, new DateTimeOffset(2026, 12, 8, 6, 0, 0, TimeSpan.Zero));
        ClassSession weekAfter = ReservedBy(Guid.NewGuid(), new DateTimeOffset(2026, 12, 15, 18, 0, 0, TimeSpan.Zero));
        weekAfter.JoinWaitlist(_memberId, _clock);
        TheMembersClassSessionsAre(before, dayAfter, weekAfter);

        // Act
        await Subscriber().HandleAsync(Cancelled(), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(before.Reservations.Select(reservation => reservation.MemberId), Is.EqualTo(new[] { _memberId }));
            Assert.That(dayAfter.Reservations, Is.Empty);
            Assert.That(weekAfter.Waitlist, Is.Empty);
            _classSessions.Verify(repository => repository.SaveAsync(before, It.IsAny<CancellationToken>()), Times.Never);
            _classSessions.Verify(repository => repository.SaveAsync(It.IsAny<ClassSession>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
        });
    }

    [Test]
    public async Task HandleAsync_AClassSessionOnTheLastTrainingDay_IsKept()
    {
        // Arrange: late in the evening of the last training day (UTC)
        ClassSession lastDay = ReservedBy(_memberId, new DateTimeOffset(2026, 12, 7, 23, 30, 0, TimeSpan.Zero));
        TheMembersClassSessionsAre(lastDay);

        // Act
        await Subscriber().HandleAsync(Cancelled(), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(lastDay.Reservations.Select(reservation => reservation.MemberId), Is.EqualTo(new[] { _memberId }));
            _classSessions.Verify(repository => repository.SaveAsync(It.IsAny<ClassSession>(), It.IsAny<CancellationToken>()), Times.Never);
        });
    }

    [Test]
    public async Task HandleAsync_AFreedSeat_PublishesTheCancelNotLateAndTheSeatTheFirstWaitlistEntryGot()
    {
        // Arrange
        var waitingMemberId = Guid.NewGuid();
        ClassSession classSession = ReservedBy(_memberId, new DateTimeOffset(2026, 12, 10, 18, 0, 0, TimeSpan.Zero));
        classSession.JoinWaitlist(waitingMemberId, _clock);
        Guid cancelledReservationId = classSession.Reservations.Single().Id;
        TheMembersClassSessionsAre(classSession);

        // Act
        await Subscriber().HandleAsync(Cancelled(), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(
            _events.Published,
            Is.EqualTo(new object[]
            {
                new ReservationCancelledEvent(cancelledReservationId.ToString(), classSession.Id.ToString(), _memberId.ToString(), classSession.StartTime, IsLateCancellation: false),
                new ReservationMadeEvent(classSession.Reservations.Single().Id.ToString(), classSession.Id.ToString(), waitingMemberId.ToString(), classSession.StartTime),
            }));
    }

    [Test]
    public async Task HandleAsync_TheSameEventTwice_CancelsAndPublishesOnce()
    {
        // Arrange: a redelivery finds the same class session, now without the member's seat
        ClassSession classSession = ReservedBy(_memberId, new DateTimeOffset(2026, 12, 10, 18, 0, 0, TimeSpan.Zero));
        TheMembersClassSessionsAre(classSession);
        MembershipCancelledSubscriber subscriber = Subscriber();
        await subscriber.HandleAsync(Cancelled(), CancellationToken.None).ConfigureAwait(false);

        // Act
        await subscriber.HandleAsync(Cancelled(), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            _classSessions.Verify(repository => repository.SaveAsync(It.IsAny<ClassSession>(), It.IsAny<CancellationToken>()), Times.Once);
            Assert.That(_events.Published, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task HandleAsync_TheSchemaExample_IsRead()
    {
        // Arrange: the example's memberId is not one of Membership's ids (a Guid), so there is nothing of the member's to free
        MembershipCancelled example = EventJson.Deserialize<MembershipCancelled>(Encoding.UTF8.GetBytes(EventSchemas.Example("membership-cancelled")));

        // Act
        await Subscriber().HandleAsync(example, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(example.LastTrainingDay, Is.EqualTo(new DateOnly(2027, 1, 31)));
            _classSessions.Verify(repository => repository.SaveAsync(It.IsAny<ClassSession>(), It.IsAny<CancellationToken>()), Times.Never);
        });
    }

    private MembershipCancelled Cancelled()
    {
        return new MembershipCancelled(_memberId.ToString(), LastTrainingDay);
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

    private MembershipCancelledSubscriber Subscriber()
    {
        return new MembershipCancelledSubscriber(
            _classSessions.Object,
            new BookingEventPublisher(_events, NullLogger<BookingEventPublisher>.Instance),
            _clock,
            NullLogger<MembershipCancelledSubscriber>.Instance);
    }
}
