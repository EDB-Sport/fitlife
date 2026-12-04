using BookingService.Application;
using BookingService.Domain;
using Microsoft.Extensions.Time.Testing;
using Moq;
using ReservationMadeEvent = FitLife.Messaging.Events.ReservationMade;

namespace BookingService.Tests.Application;

/// <summary>A Træner or an Admin changes a class session's capacity (#1029); the waitlist moves up into new seats.</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // fresh mocks for every test, so no call counts carry over
public sealed class ChangeClassSessionCapacityCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(Now);
    private readonly Mock<IClassSessionRepository> _classSessions = new();
    private readonly SavedEvents _events = new();

    [SetUp]
    public void EverySaveSucceeds()
    {
        _events.Record(_classSessions);
    }

    [Test]
    public async Task Handle_AnUnknownClassSession_IsNotFound()
    {
        // Act
        ChangeClassSessionCapacityOutcome outcome = await Handler().Handle(new ChangeClassSessionCapacityCommand(Guid.NewGuid(), 3, Staff.Admin), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(outcome, Is.EqualTo(ChangeClassSessionCapacityOutcome.ClassSessionNotFound));
        _classSessions.Verify(repository => repository.SaveAsync(It.IsAny<ClassSession>(), It.IsAny<IReadOnlyList<PendingEvent>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Handle_WhenRaised_SavesOnceWithReservationMadeForEachWaitlistEntryThatGotASeat()
    {
        // Arrange: full, two on the waitlist
        ClassSession classSession = Stored(capacity: 1);
        classSession.Reserve(Guid.NewGuid(), _clock);
        Guid first = Guid.NewGuid(), second = Guid.NewGuid();
        classSession.JoinWaitlist(first, _clock);
        classSession.JoinWaitlist(second, _clock);

        // Act
        ChangeClassSessionCapacityOutcome outcome = await Handler().Handle(new ChangeClassSessionCapacityCommand(classSession.Id, 3, Staff.Admin), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(outcome, Is.EqualTo(ChangeClassSessionCapacityOutcome.Changed));
            Assert.That(_events.Events, Is.EqualTo(new object[] { MadeFor(classSession, first), MadeFor(classSession, second) }));
        });
        _classSessions.Verify(repository => repository.SaveAsync(classSession, It.IsAny<IReadOnlyList<PendingEvent>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestCase(ChangeClassSessionCapacityOutcome.ClassSessionCancelled)]
    [TestCase(ChangeClassSessionCapacityOutcome.ClassSessionStarted)]
    [TestCase(ChangeClassSessionCapacityOutcome.CapacityUnderReservations)]
    [TestCase(ChangeClassSessionCapacityOutcome.CapacityUnderOne)]
    public async Task Handle_WhenTheAggregateRejects_PassesTheResultOnAndSavesNothing(ChangeClassSessionCapacityOutcome expected)
    {
        // Arrange
        ClassSession classSession = Stored(capacity: 3);
        classSession.Reserve(Guid.NewGuid(), _clock);
        classSession.Reserve(Guid.NewGuid(), _clock);
        int newCapacity = 4;
        switch (expected)
        {
            case ChangeClassSessionCapacityOutcome.ClassSessionCancelled:
                classSession.Cancel(_clock);
                break;
            case ChangeClassSessionCapacityOutcome.ClassSessionStarted:
                _clock.SetUtcNow(classSession.StartTime);
                break;
            case ChangeClassSessionCapacityOutcome.CapacityUnderReservations:
                newCapacity = 1;
                break;
            default:
                newCapacity = 0;
                break;
        }

        // Act
        ChangeClassSessionCapacityOutcome outcome = await Handler().Handle(new ChangeClassSessionCapacityCommand(classSession.Id, newCapacity, Staff.Admin), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(outcome, Is.EqualTo(expected));
            Assert.That(classSession.Capacity, Is.EqualTo(new Capacity(3)));
        });
        _classSessions.Verify(repository => repository.SaveAsync(It.IsAny<ClassSession>(), It.IsAny<IReadOnlyList<PendingEvent>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Handle_WithACapacityOverTheLimit_PassesTheResultOnAndSavesNothing()
    {
        // Arrange (#1206): at most 200 seats
        ClassSession classSession = Stored(capacity: 3);

        // Act
        ChangeClassSessionCapacityOutcome outcome = await Handler().Handle(new ChangeClassSessionCapacityCommand(classSession.Id, 201, Staff.Admin), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(outcome, Is.EqualTo(ChangeClassSessionCapacityOutcome.CapacityOverLimit));
            Assert.That(classSession.Capacity, Is.EqualTo(new Capacity(3)));
        });
        _classSessions.Verify(repository => repository.SaveAsync(It.IsAny<ClassSession>(), It.IsAny<IReadOnlyList<PendingEvent>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public void Handle_WhenAnotherRequestSavedFirst_LetsTheConflictThrough()
    {
        // Arrange: the refused save is answered 409 ConcurrentChange by the exception handler, as for every write (#245)
        ClassSession classSession = Stored(capacity: 1);
        _classSessions.Setup(repository => repository.SaveAsync(classSession, It.IsAny<IReadOnlyList<PendingEvent>>(), It.IsAny<CancellationToken>())).ThrowsAsync(new ConcurrencyConflictException());

        // Act
        Task Act() => Handler().Handle(new ChangeClassSessionCapacityCommand(classSession.Id, 2, Staff.Admin), CancellationToken.None);

        // Assert
        Assert.ThrowsAsync<ConcurrencyConflictException>(Act);
    }

    private static ReservationMadeEvent MadeFor(ClassSession classSession, Guid memberId)
    {
        Reservation reservation = classSession.Reservations.Single(seat => seat.MemberId == memberId);
        return new ReservationMadeEvent(reservation.Id.ToString(), classSession.Id.ToString(), memberId.ToString(), classSession.StartTime, IsFromWaitlist: true);
    }

    private ClassSession Stored(int capacity)
    {
        var classSession = new ClassSession(
            Guid.NewGuid(), new Capacity(capacity), Now.AddDays(1), new ClassSessionDetails(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(60)));
        _classSessions.Setup(repository => repository.GetByIdAsync(classSession.Id, It.IsAny<CancellationToken>())).ReturnsAsync(classSession);
        return classSession;
    }

    private ChangeClassSessionCapacityCommandHandler Handler()
    {
        return new ChangeClassSessionCapacityCommandHandler(_classSessions.Object, _clock);
    }
}
