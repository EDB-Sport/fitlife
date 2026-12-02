using BookingService.Application;
using BookingService.Domain;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace BookingService.Tests.Application;

/// <summary>Who is on a class session, for staff: the reservations and the waitlist by position (#1024).</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // fresh mocks for every test
public sealed class GetParticipantsQueryHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(Now);
    private readonly Mock<IClassSessionRepository> _classSessions = new();

    [Test]
    public async Task Handle_WithReservationsAndAWaitlist_ReturnsTheMembersAndTheWaitlistByPosition()
    {
        // Arrange: one seat, taken, and two members waiting
        (Guid reserved, Guid first, Guid second) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        ClassSession classSession = ClassSessionWithOneSeat();
        classSession.Reserve(reserved, _clock);
        classSession.JoinWaitlist(first, _clock);
        classSession.JoinWaitlist(second, _clock);

        // Act
        Participants? participants = await Handle(classSession.Id).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(participants?.ReservedMemberIds, Is.EqualTo(new[] { reserved }));
            Assert.That(participants?.WaitlistEntries, Is.EqualTo(new[] { new WaitlistPosition(first, 1), new WaitlistPosition(second, 2) }));
        });
    }

    [Test]
    public async Task Handle_WithNobodyOnTheClassSession_ReturnsTwoEmptyLists()
    {
        // Arrange
        ClassSession classSession = ClassSessionWithOneSeat();

        // Act
        Participants? participants = await Handle(classSession.Id).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(participants?.ReservedMemberIds, Is.Empty);
            Assert.That(participants?.WaitlistEntries, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_OfAnUnknownClassSession_ReturnsNull()
    {
        // Act
        Participants? participants = await Handle(Guid.NewGuid()).ConfigureAwait(false);

        // Assert
        Assert.That(participants, Is.Null);
    }

    private Task<Participants?> Handle(Guid classSessionId)
    {
        return new GetParticipantsQueryHandler(_classSessions.Object).Handle(new GetParticipantsQuery(classSessionId), CancellationToken.None);
    }

    private ClassSession ClassSessionWithOneSeat()
    {
        var classSession = new ClassSession(
            Guid.NewGuid(), new Capacity(1), Now.AddDays(1), new ClassSessionDetails(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(60)));
        _classSessions.Setup(repository => repository.GetByIdAsync(classSession.Id, It.IsAny<CancellationToken>())).ReturnsAsync(classSession);
        return classSession;
    }
}
