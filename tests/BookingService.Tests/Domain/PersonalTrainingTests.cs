using BookingService.Domain;
using Microsoft.Extensions.Time.Testing;

namespace BookingService.Tests.Domain;

/// <summary>Personal training (#1144, CONTEXT.md invariant 16): a class session of 30 minutes with one seat and no waitlist.</summary>
public sealed class PersonalTrainingTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    private readonly FakeTimeProvider _clock = new(Now);

    [Test]
    public void IsPersonalTraining_GoesByTheClassType()
    {
        // Act
        ClassSession personalTraining = Session(PersonalTraining.ClassTypeId);
        ClassSession ordinary = Session(Guid.NewGuid());

        // Assert
        Assert.That((personalTraining.IsPersonalTraining, ordinary.IsPersonalTraining), Is.EqualTo((true, false)));
    }

    [TestCase(30, 1, true)]
    [TestCase(29, 1, false)]
    [TestCase(60, 1, false)]
    [TestCase(30, 2, false)]
    public void HasItsShape_OnlyWith30MinutesAndOneSeat(int minutes, int seats, bool expected)
    {
        // Act
        bool hasItsShape = PersonalTraining.HasItsShape(minutes, seats);

        // Assert
        Assert.That(hasItsShape, Is.EqualTo(expected));
    }

    [Test]
    public void JoinWaitlist_OfATakenPersonalTraining_IsRejected()
    {
        // Arrange
        ClassSession classSession = Session(PersonalTraining.ClassTypeId);
        classSession.Reserve(Guid.NewGuid(), _clock);

        // Act
        WaitlistResult result = classSession.JoinWaitlist(Guid.NewGuid(), _clock);

        // Assert
        Assert.That((result, classSession.Waitlist.Count), Is.EqualTo((WaitlistResult.NoWaitlist, 0)));
    }

    [Test]
    public void ChangeCapacity_OfAPersonalTraining_IsRejectedAndChangesNothing()
    {
        // Arrange
        ClassSession classSession = Session(PersonalTraining.ClassTypeId);

        // Act
        ChangeCapacityResult result = classSession.ChangeCapacity(2, _clock);

        // Assert
        Assert.That((result, classSession.Capacity), Is.EqualTo((ChangeCapacityResult.PersonalTrainingShape, new Capacity(1))));
    }

    [Test]
    public void Reserve_ThenCancel_FreesThePersonalTrainingForAnotherMember()
    {
        // Arrange
        ClassSession classSession = Session(PersonalTraining.ClassTypeId);
        var first = Guid.NewGuid();
        classSession.Reserve(first, _clock);

        // Act
        ReservationResult whileTaken = classSession.Reserve(Guid.NewGuid(), _clock);
        classSession.CancelReservation(first, _clock);
        ReservationResult afterwards = classSession.Reserve(Guid.NewGuid(), _clock);

        // Assert
        Assert.That((whileTaken, afterwards), Is.EqualTo((ReservationResult.ClassSessionFull, ReservationResult.Made)));
    }

    private static ClassSession Session(Guid classTypeId)
    {
        var details = new ClassSessionDetails(Guid.NewGuid(), classTypeId, new Instructor("Mette"), TimeSpan.FromMinutes(30));
        return new ClassSession(Guid.NewGuid(), new Capacity(1), Now.AddDays(1), details);
    }
}
