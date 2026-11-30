using BookingService.Domain;
using Microsoft.Extensions.Time.Testing;

namespace BookingService.Tests.Domain;

/// <summary>A member leaves the waitlist again (#264); the join side is in ClassSessionTests. The issue named ClassSessionTests.cs, but S104 stops that file at 300 lines.</summary>
public sealed class ClassSessionLeaveWaitlistTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);
    private static readonly ClassSessionDetails Details = new(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(60));

    private static ClassSession ClassSessionWithCapacity(int capacity)
    {
        return new ClassSession(Guid.NewGuid(), new Capacity(capacity), Now.AddDays(1), Details);
    }

    [Test]
    public void LeaveWaitlist_WhenTheMemberHasAnEntry_RemovesItAndKeepsTheOrder()
    {
        // Arrange: three members wait, first come first served
        var clock = new FakeTimeProvider(Now);
        ClassSession classSession = ClassSessionWithCapacity(1);
        var firstWaitingMemberId = Guid.NewGuid();
        var secondWaitingMemberId = Guid.NewGuid();
        var thirdWaitingMemberId = Guid.NewGuid();
        classSession.Reserve(Guid.NewGuid(), clock);
        classSession.JoinWaitlist(firstWaitingMemberId, clock);
        classSession.JoinWaitlist(secondWaitingMemberId, clock);
        classSession.JoinWaitlist(thirdWaitingMemberId, clock);

        // Act: the middle member leaves
        LeaveWaitlistResult result = classSession.LeaveWaitlist(secondWaitingMemberId);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(LeaveWaitlistResult.Left));
            Assert.That(
                classSession.Waitlist.Select(waitlistEntry => waitlistEntry.MemberId),
                Is.EqualTo(new[] { firstWaitingMemberId, thirdWaitingMemberId }),
                "the entries behind keep their order");
        });
    }

    [Test]
    public void LeaveWaitlist_WhenTheMemberHasNoEntry_ChangesNothing()
    {
        // Arrange: one member waits
        var clock = new FakeTimeProvider(Now);
        ClassSession classSession = ClassSessionWithCapacity(1);
        var waitingMemberId = Guid.NewGuid();
        classSession.Reserve(Guid.NewGuid(), clock);
        classSession.JoinWaitlist(waitingMemberId, clock);

        // Act: another member leaves
        LeaveWaitlistResult result = classSession.LeaveWaitlist(Guid.NewGuid());

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(LeaveWaitlistResult.NoWaitlistEntry));
            Assert.That(classSession.Waitlist.Select(waitlistEntry => waitlistEntry.MemberId), Is.EqualTo(new[] { waitingMemberId }));
        });
    }

    [Test]
    public void LeaveWaitlist_WhenTheMemberHasAnEntry_LeavesReservationsAndDomainEventsAlone()
    {
        // Arrange: a member has the only seat and another member waits
        var clock = new FakeTimeProvider(Now);
        ClassSession classSession = ClassSessionWithCapacity(1);
        var memberWithASeatId = Guid.NewGuid();
        var waitingMemberId = Guid.NewGuid();
        classSession.Reserve(memberWithASeatId, clock);
        classSession.JoinWaitlist(waitingMemberId, clock);

        // Act
        LeaveWaitlistResult result = classSession.LeaveWaitlist(waitingMemberId);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(LeaveWaitlistResult.Left));
            Assert.That(classSession.Reservations.Select(reservation => reservation.MemberId), Is.EqualTo(new[] { memberWithASeatId }));
            Assert.That(classSession.DomainEvents, Is.Empty, "leaving the waitlist raises no event");
        });
    }
}
