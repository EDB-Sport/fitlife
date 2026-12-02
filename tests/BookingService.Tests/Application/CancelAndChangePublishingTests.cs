using BookingService.Application;
using BookingService.Domain;
using FitLife.Contracts.Testing;
using FitLife.Messaging;
using Microsoft.Extensions.Time.Testing;
using Moq;
using ClassSessionCancelledEvent = FitLife.Messaging.Events.ClassSessionCancelled;
using ClassSessionChangedEvent = FitLife.Messaging.Events.ClassSessionChanged;
using ReservationCancelledEvent = FitLife.Messaging.Events.ReservationCancelled;

namespace BookingService.Tests.Application;

/// <summary>
/// A cancelled reservation, a cancelled class session and a changed start save their event with the class session, in the same
/// write (#242, #980): the job publishes it.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // fresh fakes for every test, so nothing saved carries over
public sealed class CancelAndChangePublishingTests
{
    private const string BearerToken = "the-members-token";
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(Now);
    private readonly Mock<IMembershipClient> _membership = new();
    private readonly Mock<IClassSessionRepository> _classSessions = new();
    private readonly SavedEvents _events = new();
    private readonly Guid _accountId = Guid.NewGuid();
    private readonly Guid _memberId = Guid.NewGuid();

    [SetUp]
    public void AMemberWhoseSavesSucceed()
    {
        _membership.Setup(client => client.FindMemberAsync(_accountId, BearerToken, It.IsAny<CancellationToken>())).ReturnsAsync(MemberLookup.Found(_memberId, isActive: true));
        _events.Record(_classSessions);
    }

    [TestCase(24, false)]
    [TestCase(1, true)]
    public async Task Handle_WhenAReservationIsCancelled_SavesReservationCancelledWithTheClassSession(int hoursToStart, bool isLate)
    {
        // Arrange
        ClassSession classSession = Stored(Now.AddHours(hoursToStart), capacity: 2);
        classSession.Reserve(Guid.NewGuid(), _clock); // another member's seat, whose id must not be sent
        classSession.Reserve(_memberId, _clock);
        Guid reservationId = classSession.Reservations.Single(seat => seat.MemberId == _memberId).Id;

        // Act
        await CancelReservationAsync(classSession).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(
                _events.Events,
                Is.EqualTo(new object[] { new ReservationCancelledEvent(reservationId.ToString(), classSession.Id.ToString(), _memberId.ToString(), classSession.StartTime, isLate) }));
            _classSessions.Verify(repository => repository.SaveAsync(classSession, It.IsAny<IReadOnlyList<PendingEvent>>(), It.IsAny<CancellationToken>()), Times.Once);
        });
    }

    [Test]
    public async Task Handle_WhenAClassSessionIsCancelled_SavesClassSessionCancelledWithEveryMember()
    {
        // Arrange
        ClassSession classSession = Stored(Now.AddDays(1), capacity: 1);
        var reservedMemberId = Guid.NewGuid();
        var waitingMemberId = Guid.NewGuid();
        classSession.Reserve(reservedMemberId, _clock);
        classSession.JoinWaitlist(waitingMemberId, _clock);

        // Act
        await CancelClassSessionAsync(classSession).ConfigureAwait(false);

        // Assert
        var published = (ClassSessionCancelledEvent)_events.Events.Single();
        Assert.Multiple(() =>
        {
            Assert.That((published.ClassSessionId, published.StartTime), Is.EqualTo((classSession.Id.ToString(), classSession.StartTime)));
            Assert.That(published.MemberIds, Is.EqualTo(new[] { reservedMemberId.ToString(), waitingMemberId.ToString() }));
            _classSessions.Verify(repository => repository.SaveAsync(classSession, It.IsAny<IReadOnlyList<PendingEvent>>(), It.IsAny<CancellationToken>()), Times.Once);
        });
    }

    [Test]
    public async Task Handle_WhenAClassSessionWithNoMembersIsCancelled_SavesClassSessionCancelledWithAnEmptyList()
    {
        // Arrange
        ClassSession classSession = Stored(Now.AddDays(1), capacity: 1);

        // Act
        await CancelClassSessionAsync(classSession).ConfigureAwait(false);

        // Assert
        var published = (ClassSessionCancelledEvent)_events.Events.Single();
        Assert.That(published.MemberIds, Is.Empty);
    }

    [Test]
    public async Task Handle_WhenTheStartIsChanged_SavesClassSessionChangedWithBothStarts()
    {
        // Arrange
        ClassSession classSession = Stored(Now.AddDays(1), capacity: 1);
        var reservedMemberId = Guid.NewGuid();
        classSession.Reserve(reservedMemberId, _clock);
        classSession.JoinWaitlist(Guid.NewGuid(), _clock); // the waitlisted are not in MemberIds (#1025: WaitlistedMemberIds)
        DateTimeOffset previousStart = classSession.StartTime;
        DateTimeOffset newStart = Now.AddDays(2);

        // Act
        await ChangeStartAsync(classSession, newStart).ConfigureAwait(false);

        // Assert
        var published = (ClassSessionChangedEvent)_events.Events.Single();
        Assert.Multiple(() =>
        {
            Assert.That(
                (published.ClassSessionId, published.PreviousStartTime, published.StartTime),
                Is.EqualTo((classSession.Id.ToString(), previousStart, newStart)));
            Assert.That(published.MemberIds, Is.EqualTo(new[] { reservedMemberId.ToString() }));
            _classSessions.Verify(repository => repository.SaveAsync(classSession, It.IsAny<IReadOnlyList<PendingEvent>>(), It.IsAny<CancellationToken>()), Times.Once);
        });
    }

    [Test]
    public async Task Handle_WhenTheStartIsChanged_SavesClassSessionChangedWithTheWaitlistedMembers()
    {
        // Arrange (#1025)
        ClassSession classSession = Stored(Now.AddDays(1), capacity: 1);
        classSession.Reserve(Guid.NewGuid(), _clock);
        var waitingMemberId = Guid.NewGuid();
        classSession.JoinWaitlist(waitingMemberId, _clock);

        // Act
        await ChangeStartAsync(classSession, Now.AddDays(2)).ConfigureAwait(false);

        // Assert
        var published = (ClassSessionChangedEvent)_events.Events.Single();
        Assert.That(published.WaitlistedMemberIds, Is.EqualTo(new[] { waitingMemberId.ToString() }));
    }

    [Test]
    public async Task ReservationCancelled_AsSaved_ValidatesAgainstTheSchema()
    {
        // Arrange
        ClassSession classSession = Stored(Now.AddDays(1), capacity: 1);
        classSession.Reserve(_memberId, _clock);

        // Act
        await CancelReservationAsync(classSession).ConfigureAwait(false);

        // Assert
        Assert.That(SchemaErrors<ReservationCancelledEvent>(_events.Pending.Single()), Is.Empty);
    }

    [Test]
    public async Task ClassSessionCancelled_AsSaved_ValidatesAgainstTheSchema()
    {
        // Arrange
        ClassSession classSession = Stored(Now.AddDays(1), capacity: 1);
        classSession.Reserve(Guid.NewGuid(), _clock);

        // Act
        await CancelClassSessionAsync(classSession).ConfigureAwait(false);

        // Assert
        Assert.That(SchemaErrors<ClassSessionCancelledEvent>(_events.Pending.Single()), Is.Empty);
    }

    [Test]
    public async Task ClassSessionChanged_AsSaved_ValidatesAgainstTheSchema()
    {
        // Arrange
        ClassSession classSession = Stored(Now.AddDays(1), capacity: 1);
        classSession.Reserve(Guid.NewGuid(), _clock);

        // Act
        await ChangeStartAsync(classSession, Now.AddDays(2)).ConfigureAwait(false);

        // Assert
        Assert.That(SchemaErrors<ClassSessionChangedEvent>(_events.Pending.Single()), Is.Empty);
    }

    /// <summary>The schema errors of a saved event's body, which is what the job sends; a wrong routing key is one too.</summary>
    private static IReadOnlyList<string> SchemaErrors<TEvent>(PendingEvent saved)
        where TEvent : IIntegrationEvent
    {
        IReadOnlyList<string> errors = EventSchemas.Validate(TEvent.RoutingKey, saved.Body);
        if (string.Equals(saved.RoutingKey, TEvent.RoutingKey, StringComparison.Ordinal))
        {
            return errors;
        }

        return [.. errors, $"routing key {saved.RoutingKey}, not {TEvent.RoutingKey}"];
    }

    private ClassSession Stored(DateTimeOffset startTime, int capacity)
    {
        var classSession = new ClassSession(Guid.NewGuid(), new Capacity(capacity), startTime, new ClassSessionDetails(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(60)));
        _classSessions.Setup(repository => repository.GetByIdAsync(classSession.Id, It.IsAny<CancellationToken>())).ReturnsAsync(classSession);
        return classSession;
    }

    private Task<CancelReservationOutcome> CancelReservationAsync(ClassSession classSession)
    {
        var handler = new CancelReservationCommandHandler(_membership.Object, _classSessions.Object, _clock);
        return handler.Handle(new CancelReservationCommand(classSession.Id, _accountId, BearerToken), CancellationToken.None);
    }

    private Task<CancelClassSessionOutcome> CancelClassSessionAsync(ClassSession classSession)
    {
        var handler = new CancelClassSessionCommandHandler(_classSessions.Object, _clock);
        return handler.Handle(new CancelClassSessionCommand(classSession.Id, Staff.Admin), CancellationToken.None);
    }

    private Task<ChangeClassSessionStartOutcome> ChangeStartAsync(ClassSession classSession, DateTimeOffset newStart)
    {
        var handler = new ChangeClassSessionStartCommandHandler(_classSessions.Object, _clock);
        return handler.Handle(new ChangeClassSessionStartCommand(classSession.Id, newStart, Staff.Admin), CancellationToken.None);
    }
}
