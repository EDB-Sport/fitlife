using System.Text;
using System.Text.Json.Nodes;
using BookingService.Application;
using BookingService.Domain;
using FitLife.Contracts.Testing;
using FitLife.Correlation;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Moq;
using ReservationMadeEvent = FitLife.Messaging.Events.ReservationMade;

namespace BookingService.Tests.Application;

/// <summary>
/// A reserved seat saves <c>ReservationMade</c> with the class session, in the same write (#192, #980): the job publishes it,
/// so a RabbitMQ outage loses nothing.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // fresh fakes for every test, so nothing saved carries over
public sealed class ReservationMadePublishingTests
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
    public void AnActiveMemberWhoseSavesSucceed()
    {
        _membership.Setup(client => client.FindMemberAsync(_accountId, BearerToken, It.IsAny<CancellationToken>())).ReturnsAsync(MemberLookup.Found(_memberId, isActive: true));
        _events.Record(_classSessions);
    }

    [Test]
    public async Task Handle_WhenTheSeatIsReserved_SavesReservationMadeWithTheClassSession()
    {
        // Arrange
        ClassSession classSession = Stored(capacity: 1);

        // Act
        await Handler().Handle(Command(classSession.Id), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Reservation reservation = classSession.Reservations.Single();
        Assert.Multiple(() =>
        {
            Assert.That(
                _events.Events,
                Is.EqualTo(new object[] { new ReservationMadeEvent(reservation.Id.ToString(), classSession.Id.ToString(), _memberId.ToString(), classSession.StartTime) }));
            _classSessions.Verify(repository => repository.SaveAsync(classSession, It.IsAny<IReadOnlyList<PendingEvent>>(), It.IsAny<CancellationToken>()), Times.Once);
        });
    }

    [Test]
    public async Task Handle_WhenTheSeatIsReserved_SavesTheEventWithTheRequestsCorrelationId()
    {
        // Arrange: the job publishes later, outside the request, so the id is saved with the event
        ClassSession classSession = Stored(capacity: 1);

        // Act
        using (CorrelationContext.Begin(NullLogger.Instance, "the-requests-id"))
        {
            await Handler().Handle(Command(classSession.Id), CancellationToken.None).ConfigureAwait(false);
        }

        // Assert
        Assert.That(_events.Pending.Single().CorrelationId, Is.EqualTo("the-requests-id"));
    }

    [Test]
    public async Task Handle_WhenTheClassSessionIsFull_SavesNoEvent()
    {
        // Arrange
        ClassSession classSession = Stored(capacity: 1);
        classSession.Reserve(Guid.NewGuid(), _clock);

        // Act
        await Handler().Handle(Command(classSession.Id), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(_events.Events, Is.Empty);
    }

    [Test]
    public async Task Handle_WhenAnotherRequestSavedFirst_SavesNoEvent()
    {
        // Arrange: every save is refused (#245), so nothing is stored, the events neither
        ClassSession classSession = Stored(capacity: 1);
        _classSessions.Setup(repository => repository.SaveAsync(classSession, It.IsAny<IReadOnlyList<PendingEvent>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ConcurrencyConflictException());

        // Act
        await Handler().Handle(Command(classSession.Id), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(_events.Events, Is.Empty);
    }

    [Test]
    public async Task Handle_WhenTheSeatIsReserved_SavesAnEventThatMatchesTheSchema()
    {
        // Arrange
        ClassSession classSession = Stored(capacity: 1);

        // Act
        await Handler().Handle(Command(classSession.Id), CancellationToken.None).ConfigureAwait(false);

        // Assert: the body is what the job sends
        PendingEvent saved = _events.Pending.Single();
        IReadOnlyList<string> errors = EventSchemas.Validate(ReservationMadeEvent.RoutingKey, saved.Body);
        Assert.Multiple(() =>
        {
            Assert.That(saved.RoutingKey, Is.EqualTo(ReservationMadeEvent.RoutingKey));
            Assert.That(errors, Is.Empty);
        });
    }

    [Test]
    public void ReservationsMade_AfterAHandOverFromTheWaitlist_IsTheSeatOfTheFirstWaitlistEntry()
    {
        // Arrange
        ClassSession classSession = Stored(capacity: 1);
        var leavingMemberId = Guid.NewGuid();
        var waitingMemberId = Guid.NewGuid();
        classSession.Reserve(leavingMemberId, _clock);
        classSession.JoinWaitlist(waitingMemberId, _clock);
        classSession.CancelReservation(leavingMemberId, _clock);

        // Act
        IReadOnlyList<PendingEvent> pendingEvents = BookingEvents.ReservationsMade(classSession);

        // Assert
        Reservation fromWaitlist = classSession.Reservations.Single();
        Assert.That(
            pendingEvents.Select(BookingEvents.Read),
            Is.EqualTo(new object[] { new ReservationMadeEvent(fromWaitlist.Id.ToString(), classSession.Id.ToString(), waitingMemberId.ToString(), classSession.StartTime, IsFromWaitlist: true) }));
    }

    [Test]
    public async Task Handle_WhenTheSeatIsReserved_SavesThatTheSeatIsNotFromTheWaitlist()
    {
        // Arrange (#1297): the member reserved it now
        ClassSession classSession = Stored(capacity: 1);

        // Act
        await Handler().Handle(Command(classSession.Id), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(IsFromWaitlist(_events.Pending.Single()), Is.False);
    }

    [Test]
    public void ReservationsMade_AfterAHandOverFromTheWaitlist_SavesThatTheSeatIsFromTheWaitlist()
    {
        // Arrange (#1297): the member got the seat from the waitlist, without booking now, so Notification can say so (#1298)
        ClassSession classSession = Stored(capacity: 1);
        var leavingMemberId = Guid.NewGuid();
        classSession.Reserve(leavingMemberId, _clock);
        classSession.JoinWaitlist(Guid.NewGuid(), _clock);
        classSession.CancelReservation(leavingMemberId, _clock);

        // Act
        IReadOnlyList<PendingEvent> pendingEvents = BookingEvents.ReservationsMade(classSession);

        // Assert
        Assert.That(IsFromWaitlist(pendingEvents.Single()), Is.True);
    }

    [Test]
    public void For_TwoEvents_GivesEachItsOwnId()
    {
        // Arrange: the id is the message id Notification may see twice (at-least-once), so it is fixed when the event is saved
        var reservationMade = new ReservationMadeEvent("the-reservation", "the-class-session", "the-member", Now);

        // Act
        var first = PendingEvent.For(reservationMade);
        var second = PendingEvent.For(reservationMade);

        // Assert
        Assert.That(first.Id, Is.Not.EqualTo(second.Id).And.Not.EqualTo(Guid.Empty));
    }

    // The field as the job sends it, in the message body
    private static bool? IsFromWaitlist(PendingEvent pendingEvent)
    {
        return JsonNode.Parse(pendingEvent.Body)?["isFromWaitlist"]?.GetValue<bool>();
    }

    private ReserveSeatCommand Command(Guid classSessionId)
    {
        return new ReserveSeatCommand(classSessionId, _accountId, BearerToken);
    }

    private ClassSession Stored(int capacity)
    {
        var classSession = new ClassSession(Guid.NewGuid(), new Capacity(capacity), Now.AddDays(1), new ClassSessionDetails(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(60)));
        _classSessions.Setup(repository => repository.GetByIdAsync(classSession.Id, It.IsAny<CancellationToken>())).ReturnsAsync(classSession);
        return classSession;
    }

    private ReserveSeatCommandHandler Handler()
    {
        return new ReserveSeatCommandHandler(_membership.Object, _classSessions.Object, _clock);
    }
}
