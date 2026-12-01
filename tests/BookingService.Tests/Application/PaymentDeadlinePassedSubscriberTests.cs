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

/// <summary>A passed payment deadline frees the member's seats and waitlist entries on class sessions that haven't started (#864).</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // fresh mocks for every test, so no call counts carry over
public sealed class PaymentDeadlinePassedSubscriberTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 0, 30, 0, TimeSpan.Zero);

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
    public async Task HandleAsync_ForAPassedPaymentDeadline_CancelsOnlyClassSessionsThatHaveNotStarted()
    {
        // Arrange: the repository is asked for what starts after now, so a class session that has started is never offered
        ClassSession today = ReservedBy(_memberId, Now.AddHours(10));
        ClassSession nextWeek = ReservedBy(Guid.NewGuid(), Now.AddDays(7));
        nextWeek.JoinWaitlist(_memberId, _clock);
        TheMembersUpcomingClassSessionsAre(today, nextWeek);

        // Act
        await Subscriber().HandleAsync(Passed(), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(today.Reservations, Is.Empty);
            Assert.That(nextWeek.Waitlist, Is.Empty);
            _classSessions.Verify(repository => repository.GetUpcomingForMemberAsync(_memberId, Now, It.IsAny<CancellationToken>()), Times.Once);
            _classSessions.Verify(repository => repository.SaveAsync(It.IsAny<ClassSession>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
        });
    }

    [Test]
    public async Task HandleAsync_AFreedSeat_PublishesTheCancelNotLateAndTheSeatTheFirstWaitlistEntryGot()
    {
        // Arrange: under 2 hours before start would be late for the member's own cancellation, but the waitlist is still open at 3 hours
        var waitingMemberId = Guid.NewGuid();
        ClassSession classSession = ReservedBy(_memberId, Now.AddHours(3));
        classSession.JoinWaitlist(waitingMemberId, _clock);
        Guid cancelledReservationId = classSession.Reservations.Single().Id;
        TheMembersUpcomingClassSessionsAre(classSession);

        // Act
        await Subscriber().HandleAsync(Passed(), CancellationToken.None).ConfigureAwait(false);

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
        ClassSession classSession = ReservedBy(_memberId, Now.AddDays(2));
        TheMembersUpcomingClassSessionsAre(classSession);
        PaymentDeadlinePassedSubscriber subscriber = Subscriber();
        await subscriber.HandleAsync(Passed(), CancellationToken.None).ConfigureAwait(false);

        // Act
        await subscriber.HandleAsync(Passed(), CancellationToken.None).ConfigureAwait(false);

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
        // Arrange: the example's memberId is a Guid, as Membership sends it
        PaymentDeadlinePassed example = EventJson.Deserialize<PaymentDeadlinePassed>(Encoding.UTF8.GetBytes(EventSchemas.Example("payment-deadline-passed")));
        var exampleMemberId = Guid.Parse(example.MemberId);
        ClassSession classSession = ReservedBy(exampleMemberId, Now.AddDays(2));
        _classSessions.Setup(repository => repository.GetUpcomingForMemberAsync(exampleMemberId, Now, It.IsAny<CancellationToken>())).ReturnsAsync([classSession]);

        // Act
        await Subscriber().HandleAsync(example, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(classSession.Reservations, Is.Empty);
    }

    private PaymentDeadlinePassed Passed()
    {
        return new PaymentDeadlinePassed(_memberId.ToString(), new DateOnly(2026, 12, 1), Now);
    }

    private void TheMembersUpcomingClassSessionsAre(params ClassSession[] classSessions)
    {
        _classSessions.Setup(repository => repository.GetUpcomingForMemberAsync(_memberId, Now, It.IsAny<CancellationToken>())).ReturnsAsync(classSessions);
    }

    private ClassSession ReservedBy(Guid memberId, DateTimeOffset startTime)
    {
        var classSession = new ClassSession(Guid.NewGuid(), new Capacity(1), startTime, new ClassSessionDetails(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(60)));
        classSession.Reserve(memberId, _clock);
        return classSession;
    }

    private PaymentDeadlinePassedSubscriber Subscriber()
    {
        return new PaymentDeadlinePassedSubscriber(
            _classSessions.Object,
            new BookingEventPublisher(_events, NullLogger<BookingEventPublisher>.Instance),
            _clock,
            NullLogger<PaymentDeadlinePassedSubscriber>.Instance);
    }
}
