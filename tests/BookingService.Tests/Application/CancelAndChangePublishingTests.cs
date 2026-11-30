using System.Text;
using BookingService.Application;
using BookingService.Domain;
using FitLife.Contracts.Testing;
using FitLife.Messaging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Moq;
using ClassSessionCancelledEvent = FitLife.Messaging.Events.ClassSessionCancelled;
using ClassSessionChangedEvent = FitLife.Messaging.Events.ClassSessionChanged;
using ReservationCancelledEvent = FitLife.Messaging.Events.ReservationCancelled;

namespace BookingService.Tests.Application;

/// <summary>
/// A cancelled reservation, a cancelled class session and a changed start are published after they are stored (#242).
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // fresh fakes for every test, so nothing published carries over
public sealed class CancelAndChangePublishingTests
{
    private const string BearerToken = "the-members-token";
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(Now);
    private readonly Mock<IMembershipClient> _membership = new();
    private readonly Mock<IClassSessionRepository> _classSessions = new();
    private readonly RecordingEventPublisher _events = new();
    private readonly Guid _accountId = Guid.NewGuid();
    private readonly Guid _memberId = Guid.NewGuid();
    private bool _saved;
    private bool _savedBeforePublish;

    [SetUp]
    public void AMemberWhoseSavesSucceed()
    {
        _membership.Setup(client => client.FindMemberAsync(_accountId, BearerToken, It.IsAny<CancellationToken>())).ReturnsAsync(MemberLookup.Found(_memberId, isActive: true));
        _classSessions.Setup(repository => repository.SaveAsync(It.IsAny<ClassSession>(), It.IsAny<CancellationToken>()))
            .Callback(() => _saved = true)
            .Returns(Task.CompletedTask);
        _events.OnPublish = () => _savedBeforePublish = _saved;
    }

    [TestCase(24, false)]
    [TestCase(1, true)]
    public async Task Handle_WhenAReservationIsCancelled_PublishesReservationCancelledAfterTheSave(int hoursToStart, bool isLate)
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
                _events.Published,
                Is.EqualTo(new object[] { new ReservationCancelledEvent(reservationId.ToString(), classSession.Id.ToString(), _memberId.ToString(), classSession.StartTime, isLate) }));
            Assert.That(_savedBeforePublish, Is.True);
        });
    }

    [Test]
    public async Task Handle_WhenAClassSessionIsCancelled_PublishesClassSessionCancelledWithEveryMember()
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
        var published = (ClassSessionCancelledEvent)_events.Published.Single();
        Assert.Multiple(() =>
        {
            Assert.That((published.ClassSessionId, published.StartTime), Is.EqualTo((classSession.Id.ToString(), classSession.StartTime)));
            Assert.That(published.MemberIds, Is.EqualTo(new[] { reservedMemberId.ToString(), waitingMemberId.ToString() }));
            Assert.That(_savedBeforePublish, Is.True);
        });
    }

    [Test]
    public async Task Handle_WhenAClassSessionWithNoMembersIsCancelled_PublishesClassSessionCancelledWithAnEmptyList()
    {
        // Arrange
        ClassSession classSession = Stored(Now.AddDays(1), capacity: 1);

        // Act
        await CancelClassSessionAsync(classSession).ConfigureAwait(false);

        // Assert
        var published = (ClassSessionCancelledEvent)_events.Published.Single();
        Assert.That(published.MemberIds, Is.Empty);
    }

    [Test]
    public async Task Handle_WhenTheStartIsChanged_PublishesClassSessionChangedWithBothStarts()
    {
        // Arrange
        ClassSession classSession = Stored(Now.AddDays(1), capacity: 1);
        var reservedMemberId = Guid.NewGuid();
        classSession.Reserve(reservedMemberId, _clock);
        classSession.JoinWaitlist(Guid.NewGuid(), _clock); // the waitlisted aren't told
        DateTimeOffset previousStart = classSession.StartTime;
        DateTimeOffset newStart = Now.AddDays(2);

        // Act
        await ChangeStartAsync(classSession, newStart).ConfigureAwait(false);

        // Assert
        var published = (ClassSessionChangedEvent)_events.Published.Single();
        Assert.Multiple(() =>
        {
            Assert.That(
                (published.ClassSessionId, published.PreviousStartTime, published.StartTime),
                Is.EqualTo((classSession.Id.ToString(), previousStart, newStart)));
            Assert.That(published.MemberIds, Is.EqualTo(new[] { reservedMemberId.ToString() }));
            Assert.That(_savedBeforePublish, Is.True);
        });
    }

    [Test]
    public async Task ReservationCancelled_AsPublished_ValidatesAgainstTheSchema()
    {
        // Arrange
        ClassSession classSession = Stored(Now.AddDays(1), capacity: 1);
        classSession.Reserve(_memberId, _clock);

        // Act
        await CancelReservationAsync(classSession).ConfigureAwait(false);

        // Assert
        Assert.That(SchemaErrors((ReservationCancelledEvent)_events.Published.Single()), Is.Empty);
    }

    [Test]
    public async Task ClassSessionCancelled_AsPublished_ValidatesAgainstTheSchema()
    {
        // Arrange
        ClassSession classSession = Stored(Now.AddDays(1), capacity: 1);
        classSession.Reserve(Guid.NewGuid(), _clock);

        // Act
        await CancelClassSessionAsync(classSession).ConfigureAwait(false);

        // Assert
        Assert.That(SchemaErrors((ClassSessionCancelledEvent)_events.Published.Single()), Is.Empty);
    }

    [Test]
    public async Task ClassSessionChanged_AsPublished_ValidatesAgainstTheSchema()
    {
        // Arrange
        ClassSession classSession = Stored(Now.AddDays(1), capacity: 1);
        classSession.Reserve(Guid.NewGuid(), _clock);

        // Act
        await ChangeStartAsync(classSession, Now.AddDays(2)).ConfigureAwait(false);

        // Assert
        Assert.That(SchemaErrors((ClassSessionChangedEvent)_events.Published.Single()), Is.Empty);
    }

    [Test]
    public async Task Handle_WhenPublishingThrows_TheClassSessionIsStillCancelled()
    {
        // Arrange: RabbitMQ is down; there is no outbox, so the event is lost (as in #192)
        ClassSession classSession = Stored(Now.AddDays(1), capacity: 1);
        _events.Failure = new InvalidOperationException("RabbitMQ is down.");

        // Act
        CancelClassSessionOutcome outcome = await CancelClassSessionAsync(classSession).ConfigureAwait(false);

        // Assert
        Assert.That((outcome, classSession.IsCancelled, _saved), Is.EqualTo((CancelClassSessionOutcome.Cancelled, true, true)));
    }

    private static IReadOnlyList<string> SchemaErrors<TEvent>(TEvent published)
        where TEvent : IIntegrationEvent
    {
        return EventSchemas.Validate(TEvent.RoutingKey, Encoding.UTF8.GetString(EventJson.Serialize(published)));
    }

    private ClassSession Stored(DateTimeOffset startTime, int capacity)
    {
        var classSession = new ClassSession(Guid.NewGuid(), new Capacity(capacity), startTime, new ClassSessionDetails(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(60)));
        _classSessions.Setup(repository => repository.GetByIdAsync(classSession.Id, It.IsAny<CancellationToken>())).ReturnsAsync(classSession);
        return classSession;
    }

    private BookingEventPublisher Publisher()
    {
        return new BookingEventPublisher(_events, NullLogger<BookingEventPublisher>.Instance);
    }

    private Task<CancelReservationOutcome> CancelReservationAsync(ClassSession classSession)
    {
        var handler = new CancelReservationCommandHandler(_membership.Object, _classSessions.Object, Publisher(), _clock);
        return handler.Handle(new CancelReservationCommand(classSession.Id, _accountId, BearerToken), CancellationToken.None);
    }

    private Task<CancelClassSessionOutcome> CancelClassSessionAsync(ClassSession classSession)
    {
        var handler = new CancelClassSessionCommandHandler(_classSessions.Object, Publisher(), _clock);
        return handler.Handle(new CancelClassSessionCommand(classSession.Id), CancellationToken.None);
    }

    private Task<ChangeClassSessionStartOutcome> ChangeStartAsync(ClassSession classSession, DateTimeOffset newStart)
    {
        var handler = new ChangeClassSessionStartCommandHandler(_classSessions.Object, Publisher(), _clock);
        return handler.Handle(new ChangeClassSessionStartCommand(classSession.Id, newStart), CancellationToken.None);
    }
}
