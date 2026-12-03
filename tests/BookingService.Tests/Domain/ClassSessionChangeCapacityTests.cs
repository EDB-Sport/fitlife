using BookingService.Domain;
using Microsoft.Extensions.Time.Testing;

namespace BookingService.Tests.Domain;

/// <summary>
/// A Træner or Admin changes a class session's capacity (#1029, CONTEXT.md invariant 15): new seats go to the waitlist in order,
/// and the capacity never drops below the reservations or under 1.
/// </summary>
public sealed class ClassSessionChangeCapacityTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly ClassSessionDetails Details = new(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(60));
    private readonly FakeTimeProvider _clock = new(Now);

    [Test]
    public void ChangeCapacity_Raised_GivesTheNewSeatsToTheFirstWaitlistEntriesInOrder()
    {
        // Arrange: full with one seat, three on the waitlist
        ClassSession classSession = ClassSessionWith(capacity: 1, startTime: Now.AddDays(1));
        classSession.Reserve(Guid.NewGuid(), _clock);
        Guid first = Guid.NewGuid(), second = Guid.NewGuid(), third = Guid.NewGuid();
        classSession.JoinWaitlist(first, _clock);
        classSession.JoinWaitlist(second, _clock);
        classSession.JoinWaitlist(third, _clock);

        // Act
        ChangeCapacityResult result = classSession.ChangeCapacity(3, _clock);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(ChangeCapacityResult.Changed));
            Assert.That(classSession.Capacity, Is.EqualTo(new Capacity(3)));
            Assert.That(classSession.Reservations.Skip(1).Select(reservation => (reservation.MemberId, reservation.IsFromWaitlist)), Is.EqualTo(new[] { (first, true), (second, true) }));
            Assert.That(classSession.Waitlist.Select(waitlistEntry => waitlistEntry.MemberId), Is.EqualTo(new[] { third }));
            Assert.That(classSession.DomainEvents, Is.EqualTo(new DomainEvent[] { new ReservationMade(classSession.Id, first), new ReservationMade(classSession.Id, second) }));
        });
    }

    [Test]
    public void ChangeCapacity_RaisedWithAnEmptyWaitlist_LeavesTheNewSeatsFree()
    {
        // Arrange
        ClassSession classSession = ClassSessionWith(capacity: 1, startTime: Now.AddDays(1));
        classSession.Reserve(Guid.NewGuid(), _clock);

        // Act
        ChangeCapacityResult result = classSession.ChangeCapacity(4, _clock);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(ChangeCapacityResult.Changed));
            Assert.That(classSession.FreeSeats, Is.EqualTo(3));
            Assert.That(classSession.DomainEvents, Is.Empty);
        });
    }

    [Test]
    public void ChangeCapacity_RaisedAfterTheWaitlistHasClosed_LeavesTheNewSeatsFreeAndExpiresTheWaitlist()
    {
        // Arrange: the waitlist closes 2 hours before start (invariant 6), as for a cancelled seat
        var clock = new FakeTimeProvider(Now);
        ClassSession classSession = ClassSessionWith(capacity: 1, startTime: Now.AddHours(3));
        classSession.Reserve(Guid.NewGuid(), clock);
        var waitingMemberId = Guid.NewGuid();
        classSession.JoinWaitlist(waitingMemberId, clock);
        clock.Advance(TimeSpan.FromHours(1));

        // Act
        ChangeCapacityResult result = classSession.ChangeCapacity(2, clock);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(ChangeCapacityResult.Changed));
            Assert.That(classSession.FreeSeats, Is.EqualTo(1));
            Assert.That(classSession.Waitlist, Is.Empty);
            Assert.That(classSession.DomainEvents, Is.EqualTo(new DomainEvent[] { new WaitlistEntryExpired(classSession.Id, waitingMemberId) }));
        });
    }

    [Test]
    public void ChangeCapacity_LoweredToAsManyAsTheReservations_Lowers()
    {
        // Arrange
        ClassSession classSession = ClassSessionWith(capacity: 5, startTime: Now.AddDays(1));
        classSession.Reserve(Guid.NewGuid(), _clock);
        classSession.Reserve(Guid.NewGuid(), _clock);

        // Act
        ChangeCapacityResult result = classSession.ChangeCapacity(2, _clock);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(ChangeCapacityResult.Changed));
            Assert.That(classSession.Capacity, Is.EqualTo(new Capacity(2)));
            Assert.That(classSession.Reservations, Has.Count.EqualTo(2));
            Assert.That(classSession.FreeSeats, Is.Zero);
        });
    }

    [Test]
    public void ChangeCapacity_LoweredToOneUnderTheReservations_IsRejectedAndChangesNothing()
    {
        // Arrange
        ClassSession classSession = ClassSessionWith(capacity: 5, startTime: Now.AddDays(1));
        classSession.Reserve(Guid.NewGuid(), _clock);
        classSession.Reserve(Guid.NewGuid(), _clock);

        // Act
        ChangeCapacityResult result = classSession.ChangeCapacity(1, _clock);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(ChangeCapacityResult.CapacityUnderReservations));
            Assert.That(classSession.Capacity, Is.EqualTo(new Capacity(5)));
            Assert.That(classSession.Reservations, Has.Count.EqualTo(2));
            Assert.That(classSession.DomainEvents, Is.Empty);
        });
    }

    [Test]
    public void ChangeCapacity_ToOne_Lowers()
    {
        // Arrange
        ClassSession classSession = ClassSessionWith(capacity: 5, startTime: Now.AddDays(1));

        // Act
        ChangeCapacityResult result = classSession.ChangeCapacity(1, _clock);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(ChangeCapacityResult.Changed));
            Assert.That(classSession.Capacity, Is.EqualTo(new Capacity(1)));
        });
    }

    [Test]
    public void ChangeCapacity_ToZero_IsRejectedAndChangesNothing()
    {
        // Arrange
        ClassSession classSession = ClassSessionWith(capacity: 5, startTime: Now.AddDays(1));

        // Act
        ChangeCapacityResult result = classSession.ChangeCapacity(0, _clock);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(ChangeCapacityResult.CapacityUnderOne));
            Assert.That(classSession.Capacity, Is.EqualTo(new Capacity(5)));
        });
    }

    [Test]
    public void ChangeCapacity_OnACancelledClassSession_IsRejected()
    {
        // Arrange
        ClassSession classSession = ClassSessionWith(capacity: 1, startTime: Now.AddDays(1));
        classSession.Cancel(_clock);

        // Act
        ChangeCapacityResult result = classSession.ChangeCapacity(3, _clock);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(ChangeCapacityResult.ClassSessionCancelled));
            Assert.That(classSession.Capacity, Is.EqualTo(new Capacity(1)));
        });
    }

    [Test]
    public void ChangeCapacity_AtTheStart_IsRejectedAndRaisesNothing()
    {
        // Arrange: full, one on the waitlist, and the start is now
        var clock = new FakeTimeProvider(Now);
        ClassSession classSession = ClassSessionWith(capacity: 1, startTime: Now.AddHours(3));
        classSession.Reserve(Guid.NewGuid(), clock);
        classSession.JoinWaitlist(Guid.NewGuid(), clock);
        clock.Advance(TimeSpan.FromHours(3));

        // Act
        ChangeCapacityResult result = classSession.ChangeCapacity(2, clock);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(ChangeCapacityResult.ClassSessionStarted));
            Assert.That(classSession.Capacity, Is.EqualTo(new Capacity(1)));
            Assert.That(classSession.Waitlist, Has.Count.EqualTo(1));
            Assert.That(classSession.DomainEvents, Is.Empty);
        });
    }

    [Test]
    public void ChangeCapacity_JustBeforeTheStart_Changes()
    {
        // Arrange
        var clock = new FakeTimeProvider(Now);
        ClassSession classSession = ClassSessionWith(capacity: 1, startTime: Now.AddHours(3));
        clock.Advance(TimeSpan.FromHours(3) - TimeSpan.FromTicks(1));

        // Act
        ChangeCapacityResult result = classSession.ChangeCapacity(2, clock);

        // Assert
        Assert.That(result, Is.EqualTo(ChangeCapacityResult.Changed));
    }

    [Test]
    public void ChangeCapacity_ToTheMaximum_Changes()
    {
        // Arrange (#1206): a class session has at most 200 seats
        ClassSession classSession = ClassSessionWith(capacity: 5, startTime: Now.AddDays(1));

        // Act
        ChangeCapacityResult result = classSession.ChangeCapacity(200, _clock);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(ChangeCapacityResult.Changed));
            Assert.That(classSession.Capacity, Is.EqualTo(new Capacity(200)));
        });
    }

    [Test]
    public void ChangeCapacity_OneOverTheMaximum_IsRejectedAndChangesNothing()
    {
        // Arrange: one seat past the limit
        ClassSession classSession = ClassSessionWith(capacity: 5, startTime: Now.AddDays(1));

        // Act
        ChangeCapacityResult result = classSession.ChangeCapacity(201, _clock);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(ChangeCapacityResult.CapacityOverLimit));
            Assert.That(classSession.Capacity, Is.EqualTo(new Capacity(5)));
            Assert.That(classSession.DomainEvents, Is.Empty);
        });
    }

    private static ClassSession ClassSessionWith(int capacity, DateTimeOffset startTime)
    {
        return new ClassSession(Guid.NewGuid(), new Capacity(capacity), startTime, Details);
    }
}
