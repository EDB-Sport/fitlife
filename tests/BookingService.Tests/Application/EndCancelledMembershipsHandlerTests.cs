using BookingService.Application;
using BookingService.Domain;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Moq;
using ReservationCancelledEvent = FitLife.Messaging.Events.ReservationCancelled;
using ReservationMadeEvent = FitLife.Messaging.Events.ReservationMade;

namespace BookingService.Tests.Application;

/// <summary>
/// Afsluttet (#913): once a cancelled membership's last training day has passed, the member's seats and waitlist entries after
/// that day are freed; those up to and on it stay. Before then nothing is freed: the member keeps the right to book.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // fresh mocks for every test, so no call counts carry over
public sealed class EndCancelledMembershipsHandlerTests
{
    private static readonly DateOnly LastTrainingDay = new(2026, 12, 7);
    private static readonly DateTimeOffset DayAfter = new(2026, 12, 8, 0, 30, 0, TimeSpan.Zero);

    private FakeTimeProvider _clock = new(DayAfter);
    private readonly Mock<IClassSessionRepository> _classSessions = new();
    private readonly InMemoryCancelledMemberships _cancelledMemberships = new();
    private readonly SavedEvents _events = new();
    private readonly Guid _memberId = Guid.NewGuid();

    [SetUp]
    public void EverySaveSucceeds()
    {
        _events.Record(_classSessions);
        _cancelledMemberships.Stored.Add(new CancelledMembership(_memberId, LastTrainingDay));
    }

    [Test]
    public async Task HandleAsync_TheDayAfterTheLastTrainingDay_FreesOnlyClassSessionsAfterIt()
    {
        // Arrange: on the last training day (late, UTC), the day after, and a waitlist entry a week later
        var booked = new FakeTimeProvider(new DateTimeOffset(2026, 11, 24, 12, 0, 0, TimeSpan.Zero));
        ClassSession lastDay = ReservedBy(_memberId, new DateTimeOffset(2026, 12, 7, 23, 30, 0, TimeSpan.Zero), booked);
        ClassSession dayAfter = ReservedBy(_memberId, new DateTimeOffset(2026, 12, 8, 18, 0, 0, TimeSpan.Zero), booked);
        ClassSession weekAfter = ReservedBy(Guid.NewGuid(), new DateTimeOffset(2026, 12, 15, 18, 0, 0, TimeSpan.Zero), booked);
        weekAfter.JoinWaitlist(_memberId, booked);
        TheMembersClassSessionsAre(dayAfter, weekAfter);

        // Act
        int ended = await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(ended, Is.EqualTo(1));
            Assert.That(lastDay.Reservations.Select(reservation => reservation.MemberId), Is.EqualTo(new[] { _memberId }));
            Assert.That(dayAfter.Reservations, Is.Empty);
            Assert.That(weekAfter.Waitlist, Is.Empty);
            _classSessions.Verify(repository => repository.SaveAsync(It.IsAny<ClassSession>(), It.IsAny<IReadOnlyList<PendingEvent>>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
            Assert.That(_cancelledMemberships.Stored, Is.Empty, "forgotten once its seats are freed");
        });
    }

    [Test]
    public async Task HandleAsync_OnTheLastTrainingDay_FreesNothing()
    {
        // Arrange: late in the evening of the last training day, the membership is still Opsagt
        _clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 7, 23, 59, 0, TimeSpan.Zero));
        TheMembersClassSessionsAre(ReservedBy(_memberId, new DateTimeOffset(2026, 12, 10, 18, 0, 0, TimeSpan.Zero), _clock));

        // Act
        int ended = await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(ended, Is.Zero);
            _classSessions.Verify(repository => repository.SaveAsync(It.IsAny<ClassSession>(), It.IsAny<IReadOnlyList<PendingEvent>>(), It.IsAny<CancellationToken>()), Times.Never);
            Assert.That(_cancelledMemberships.Stored, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task HandleAsync_AfterTheCancellationWasTakenBack_KeepsTheSeatsAfterTheOldLastTrainingDay()
    {
        // Arrange: Opsigelse trukket tilbage before the last training day (#1290), and the day after it has come
        var booked = new FakeTimeProvider(new DateTimeOffset(2026, 11, 24, 12, 0, 0, TimeSpan.Zero));
        ClassSession dayAfter = ReservedBy(_memberId, new DateTimeOffset(2026, 12, 8, 18, 0, 0, TimeSpan.Zero), booked);
        TheMembersClassSessionsAre(dayAfter);
        var withdrawn = new MembershipCancellationWithdrawnSubscriber(_cancelledMemberships, NullLogger<MembershipCancellationWithdrawnSubscriber>.Instance);
        await withdrawn.HandleAsync(
            new FitLife.Messaging.Events.MembershipCancellationWithdrawn(_memberId.ToString(), LastTrainingDay, new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero)),
            CancellationToken.None).ConfigureAwait(false);

        // Act
        int ended = await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(ended, Is.Zero);
            Assert.That(dayAfter.Reservations.Select(reservation => reservation.MemberId), Is.EqualTo(new[] { _memberId }));
            _classSessions.Verify(repository => repository.SaveAsync(It.IsAny<ClassSession>(), It.IsAny<IReadOnlyList<PendingEvent>>(), It.IsAny<CancellationToken>()), Times.Never);
            Assert.That(_cancelledMemberships.Stored, Is.Empty);
        });
    }

    [Test]
    public async Task HandleAsync_AFreedSeat_PublishesTheCancelNotLateAndTheSeatTheFirstWaitlistEntryGot()
    {
        // Arrange
        var booked = new FakeTimeProvider(new DateTimeOffset(2026, 11, 24, 12, 0, 0, TimeSpan.Zero));
        var waitingMemberId = Guid.NewGuid();
        ClassSession classSession = ReservedBy(_memberId, new DateTimeOffset(2026, 12, 10, 18, 0, 0, TimeSpan.Zero), booked);
        classSession.JoinWaitlist(waitingMemberId, booked);
        Guid cancelledReservationId = classSession.Reservations.Single().Id;
        TheMembersClassSessionsAre(classSession);

        // Act
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(
            _events.Events,
            Is.EqualTo(new object[]
            {
                new ReservationCancelledEvent(cancelledReservationId.ToString(), classSession.Id.ToString(), _memberId.ToString(), classSession.StartTime, IsLateCancellation: false),
                new ReservationMadeEvent(classSession.Reservations.Single().Id.ToString(), classSession.Id.ToString(), waitingMemberId.ToString(), classSession.StartTime),
            }));
    }

    [Test]
    public void HandleAsync_WhenASaveFails_KeepsTheMembershipForTheNextRun()
    {
        // Arrange
        TheMembersClassSessionsAre(ReservedBy(_memberId, new DateTimeOffset(2026, 12, 10, 18, 0, 0, TimeSpan.Zero), new FakeTimeProvider(new DateTimeOffset(2026, 11, 24, 12, 0, 0, TimeSpan.Zero))));
        _classSessions.Setup(repository => repository.SaveAsync(It.IsAny<ClassSession>(), It.IsAny<IReadOnlyList<PendingEvent>>(), It.IsAny<CancellationToken>())).ThrowsAsync(new TimeoutException("MongoDB didn't answer."));

        // Act & Assert
        Assert.Multiple(() =>
        {
            Assert.ThrowsAsync<TimeoutException>(() => Handler().HandleAsync(CancellationToken.None));
            Assert.That(_cancelledMemberships.Stored, Has.Count.EqualTo(1));
        });
    }

    private void TheMembersClassSessionsAre(params ClassSession[] classSessions)
    {
        _classSessions.Setup(repository => repository.GetUpcomingForMemberAsync(_memberId, _clock.GetUtcNow(), It.IsAny<CancellationToken>())).ReturnsAsync(classSessions);
    }

    private static ClassSession ReservedBy(Guid memberId, DateTimeOffset startTime, TimeProvider clock)
    {
        var classSession = new ClassSession(Guid.NewGuid(), new Capacity(1), startTime, new ClassSessionDetails(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(60)));
        classSession.Reserve(memberId, clock);
        return classSession;
    }

    private EndCancelledMembershipsHandler Handler()
    {
        return new EndCancelledMembershipsHandler(
            _cancelledMemberships,
            _classSessions.Object,
            _clock);
    }

    /// <summary>The cancelled memberships, with the real rule of what has ended: a last training day before today.</summary>
    private sealed class InMemoryCancelledMemberships : ICancelledMembershipRepository
    {
        public List<CancelledMembership> Stored { get; } = [];

        public Task SaveAsync(CancelledMembership cancelledMembership, CancellationToken cancellationToken)
        {
            Stored.RemoveAll(stored => stored.MemberId == cancelledMembership.MemberId);
            Stored.Add(cancelledMembership);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<CancelledMembership>> ListEndedAsync(DateOnly today, CancellationToken cancellationToken)
        {
            return Task.FromResult<IReadOnlyList<CancelledMembership>>([.. Stored.Where(stored => stored.LastTrainingDay < today)]);
        }

        public Task RemoveAsync(Guid memberId, CancellationToken cancellationToken)
        {
            Stored.RemoveAll(stored => stored.MemberId == memberId);
            return Task.CompletedTask;
        }
    }
}
