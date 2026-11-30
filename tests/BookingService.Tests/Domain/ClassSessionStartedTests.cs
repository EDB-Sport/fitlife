using BookingService.Domain;
using Microsoft.Extensions.Time.Testing;

namespace BookingService.Tests.Domain;

/// <summary>
/// A class session that has started can't be reserved (#312, CONTEXT.md invariant 10), and a reservation on it can't be
/// cancelled (#539, invariant 12); until its start both can.
/// </summary>
public sealed class ClassSessionStartedTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);
    private static readonly ClassSessionDetails Details = new(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(60));
    private readonly FakeTimeProvider _clock = new(Now);

    private static ClassSession ClassSessionStartingAt(DateTimeOffset startTime)
    {
        return new ClassSession(Guid.NewGuid(), new Capacity(1), startTime, Details);
    }

    [TestCase(0)]
    [TestCase(-30)]
    public void Reserve_AfterTheClassSessionHasStarted_IsRejected(int minutesFromNow)
    {
        // Arrange
        ClassSession classSession = ClassSessionStartingAt(Now.AddMinutes(minutesFromNow));

        // Act
        ReservationResult result = classSession.Reserve(Guid.NewGuid(), _clock);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(ReservationResult.ClassSessionStarted));
            Assert.That(classSession.Reservations, Is.Empty);
        });
    }

    [Test]
    public void Reserve_JustBeforeStart_IsReserved()
    {
        // Arrange
        ClassSession classSession = ClassSessionStartingAt(Now.AddSeconds(1));

        // Act
        ReservationResult result = classSession.Reserve(Guid.NewGuid(), _clock);

        // Assert
        Assert.That(result, Is.EqualTo(ReservationResult.Made));
    }

    [TestCase(0)]
    [TestCase(-30)]
    public void CancelReservation_AfterTheClassSessionHasStarted_IsRejected(int minutesFromNow)
    {
        // Arrange: a full class session with a waitlist entry, both made the day before it started
        ClassSession classSession = ClassSessionStartingAt(Now.AddMinutes(minutesFromNow));
        var dayBefore = new FakeTimeProvider(classSession.StartTime.AddDays(-1));
        var memberId = Guid.NewGuid();
        var waitingMemberId = Guid.NewGuid();
        classSession.Reserve(memberId, dayBefore);
        classSession.JoinWaitlist(waitingMemberId, dayBefore);

        // Act
        CancellationResult result = classSession.CancelReservation(memberId, _clock);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(CancellationResult.ClassSessionStarted));
            Assert.That(classSession.Reservations.Select(reservation => reservation.MemberId), Is.EqualTo(new[] { memberId }));
            Assert.That(classSession.Waitlist.Select(waitlistEntry => waitlistEntry.MemberId), Is.EqualTo(new[] { waitingMemberId }));
            Assert.That(classSession.DomainEvents, Is.Empty);
        });
    }

    [Test]
    public void CancelReservation_JustBeforeStart_IsALateCancellation()
    {
        // Arrange
        ClassSession classSession = ClassSessionStartingAt(Now.AddSeconds(1));
        var memberId = Guid.NewGuid();
        classSession.Reserve(memberId, _clock);

        // Act
        CancellationResult result = classSession.CancelReservation(memberId, _clock);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(CancellationResult.Cancelled));
            Assert.That(classSession.DomainEvents, Is.EqualTo(new DomainEvent[] { new ReservationCancelled(classSession.Id, memberId, IsLateCancellation: true) }));
        });
    }
}
