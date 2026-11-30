using BookingService.Domain;
using Microsoft.Extensions.Time.Testing;

namespace BookingService.Tests.Domain;

/// <summary>
/// A membership that stops giving the right to book (a pause, #243) frees the member's seat and waitlist entry: never a late
/// cancellation, and the seat is handed on as when the member cancels it.
/// </summary>
public sealed class ClassSessionCancelForMembershipTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);
    private static readonly ClassSessionDetails Details = new(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(60));
    private readonly FakeTimeProvider _clock = new(Now);

    private static ClassSession ClassSessionWithCapacity(int capacity)
    {
        return new ClassSession(Guid.NewGuid(), new Capacity(capacity), Now.AddDays(1), Details);
    }

    private static ClassSession ClassSessionStartingAt(DateTimeOffset startTime)
    {
        return new ClassSession(Guid.NewGuid(), new Capacity(1), startTime, Details);
    }

    [Test]
    public void CancelForMembership_UnderTwoHoursBeforeStart_IsNotALateCancellation()
    {
        // Arrange: a member's own cancellation now would be late (#243)
        ClassSession classSession = ClassSessionStartingAt(Now.AddHours(2).AddMinutes(-1));
        var memberId = Guid.NewGuid();
        classSession.Reserve(memberId, _clock);

        // Act
        CancellationResult result = classSession.CancelForMembership(memberId, _clock);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(CancellationResult.Cancelled));
            Assert.That(classSession.Reservations, Is.Empty);
            Assert.That(classSession.DomainEvents, Is.EqualTo(new DomainEvent[] { new ReservationCancelled(classSession.Id, memberId, IsLateCancellation: false) }));
        });
    }

    [Test]
    public void CancelForMembership_WithAWaitlistEntry_RemovesTheEntry()
    {
        // Arrange
        ClassSession classSession = ClassSessionWithCapacity(1);
        var waitingMemberId = Guid.NewGuid();
        var otherWaitingMemberId = Guid.NewGuid();
        classSession.Reserve(Guid.NewGuid(), _clock);
        classSession.JoinWaitlist(waitingMemberId, _clock);
        classSession.JoinWaitlist(otherWaitingMemberId, _clock);

        // Act
        CancellationResult result = classSession.CancelForMembership(waitingMemberId, _clock);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(CancellationResult.Cancelled));
            Assert.That(classSession.Waitlist.Select(waitlistEntry => waitlistEntry.MemberId), Is.EqualTo(new[] { otherWaitingMemberId }));
            Assert.That(classSession.Reservations, Has.Count.EqualTo(1));
            Assert.That(classSession.DomainEvents, Is.Empty);
        });
    }

    [Test]
    public void CancelForMembership_OnAFullClassSession_GivesTheSeatToTheFirstWaitlistEntry()
    {
        // Arrange
        ClassSession classSession = ClassSessionWithCapacity(1);
        var memberId = Guid.NewGuid();
        var firstWaitingMemberId = Guid.NewGuid();
        classSession.Reserve(memberId, _clock);
        classSession.JoinWaitlist(firstWaitingMemberId, _clock);

        // Act
        CancellationResult result = classSession.CancelForMembership(memberId, _clock);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(CancellationResult.Cancelled));
            Assert.That(classSession.Reservations.Select(reservation => reservation.MemberId), Is.EqualTo(new[] { firstWaitingMemberId }));
            Assert.That(classSession.Reservations.Single().IsFromWaitlist, Is.True);
            Assert.That(classSession.Waitlist, Is.Empty);
            Assert.That(
                classSession.DomainEvents,
                Is.EqualTo(new DomainEvent[]
                {
                    new ReservationCancelled(classSession.Id, memberId, IsLateCancellation: false),
                    new ReservationMade(classSession.Id, firstWaitingMemberId),
                }));
        });
    }

    [Test]
    public void CancelForMembership_WhenTheMemberHasNeitherReservationNorWaitlistEntry_ChangesNothing()
    {
        // Arrange
        ClassSession classSession = ClassSessionWithCapacity(1);
        classSession.Reserve(Guid.NewGuid(), _clock);
        classSession.JoinWaitlist(Guid.NewGuid(), _clock);

        // Act
        CancellationResult result = classSession.CancelForMembership(Guid.NewGuid(), _clock);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(CancellationResult.NoReservation));
            Assert.That(classSession.Reservations, Has.Count.EqualTo(1));
            Assert.That(classSession.Waitlist, Has.Count.EqualTo(1));
            Assert.That(classSession.DomainEvents, Is.Empty);
        });
    }

    [Test]
    public void CancelForMembership_FromTwoHoursBeforeStart_LeavesTheSeatFreeAndTheWaitlistExpires()
    {
        // Arrange: the waitlist is closed from 2 hours before start (#610), also for a seat a pause frees
        ClassSession classSession = ClassSessionStartingAt(Now.AddHours(3));
        var memberId = Guid.NewGuid();
        var waitingMemberId = Guid.NewGuid();
        classSession.Reserve(memberId, _clock);
        classSession.JoinWaitlist(waitingMemberId, _clock);
        _clock.Advance(TimeSpan.FromHours(1));

        // Act
        classSession.CancelForMembership(memberId, _clock);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(classSession.Reservations, Is.Empty);
            Assert.That(classSession.Waitlist, Is.Empty);
            Assert.That(
                classSession.DomainEvents,
                Is.EqualTo(new DomainEvent[]
                {
                    new ReservationCancelled(classSession.Id, memberId, IsLateCancellation: false),
                    new WaitlistEntryExpired(classSession.Id, waitingMemberId),
                }));
        });
    }
}
