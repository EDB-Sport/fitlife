using BookingService.Application;
using BookingService.Domain;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace BookingService.Tests.Application;

/// <summary>A member sees who else is on a class session, only when they have a reservation on it themself (#1145).</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class GetOtherMembersQueryHandlerTests
{
    private const string BearerToken = "the-members-token";
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(Now);
    private readonly Mock<IMembershipClient> _membership = new();
    private readonly Mock<IClassSessionRepository> _classSessions = new();
    private readonly Guid _accountId = Guid.NewGuid();

    [Test]
    public async Task Handle_WithAReservation_ReturnsTheOthersAndNotTheMemberNorTheWaitlist()
    {
        // Arrange
        var me = Guid.NewGuid();
        var first = Guid.NewGuid();
        var last = Guid.NewGuid();
        ClassSession classSession = Stored(first, me, last);
        classSession.JoinWaitlist(Guid.NewGuid(), _clock);
        MembershipAnswers(MemberLookup.Found(me, isActive: true));

        // Act
        GetOtherMembersResult result = await Handler().Handle(Query(classSession.Id), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.Outcome, Is.EqualTo(GetOtherMembersOutcome.Found));
            Assert.That(result.MemberIds, Is.EqualTo(new[] { first, last }));
        });
    }

    [Test]
    public async Task Handle_WhenTheMemberIsAlone_ReturnsNobody()
    {
        // Arrange
        var me = Guid.NewGuid();
        ClassSession classSession = Stored(me);
        MembershipAnswers(MemberLookup.Found(me, isActive: true));

        // Act
        GetOtherMembersResult result = await Handler().Handle(Query(classSession.Id), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.Outcome, Is.EqualTo(GetOtherMembersOutcome.Found));
            Assert.That(result.MemberIds, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WithoutAReservation_TellsNothing()
    {
        // Arrange
        ClassSession classSession = Stored(Guid.NewGuid());
        MembershipAnswers(MemberLookup.Found(Guid.NewGuid(), isActive: true));

        // Act
        GetOtherMembersResult result = await Handler().Handle(Query(classSession.Id), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.Outcome, Is.EqualTo(GetOtherMembersOutcome.NoReservation));
            Assert.That(result.MemberIds, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenTheMemberIsOnlyOnTheWaitlist_TellsNothing()
    {
        // Arrange
        var me = Guid.NewGuid();
        ClassSession classSession = Stored(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        classSession.JoinWaitlist(me, _clock);
        MembershipAnswers(MemberLookup.Found(me, isActive: true));

        // Act
        GetOtherMembersResult result = await Handler().Handle(Query(classSession.Id), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(result.Outcome, Is.EqualTo(GetOtherMembersOutcome.NoReservation));
    }

    [Test]
    public async Task Handle_WhenTheAccountIsNotAMember_TellsNothing()
    {
        // Arrange
        ClassSession classSession = Stored(Guid.NewGuid());
        MembershipAnswers(MemberLookup.NotAMember);

        // Act
        GetOtherMembersResult result = await Handler().Handle(Query(classSession.Id), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(result.Outcome, Is.EqualTo(GetOtherMembersOutcome.NoReservation));
    }

    [Test]
    public async Task Handle_WhenMembershipIsUnavailable_SaysSo()
    {
        // Arrange
        ClassSession classSession = Stored(Guid.NewGuid());
        MembershipAnswers(MemberLookup.Unavailable);

        // Act
        GetOtherMembersResult result = await Handler().Handle(Query(classSession.Id), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(result.Outcome, Is.EqualTo(GetOtherMembersOutcome.MembershipUnavailable));
    }

    [Test]
    public async Task Handle_WhenTheClassSessionDoesNotExist_SaysNotFound()
    {
        // Arrange
        MembershipAnswers(MemberLookup.Found(Guid.NewGuid(), isActive: true));

        // Act
        GetOtherMembersResult result = await Handler().Handle(Query(Guid.NewGuid()), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(result.Outcome, Is.EqualTo(GetOtherMembersOutcome.ClassSessionNotFound));
    }

    private GetOtherMembersQuery Query(Guid classSessionId)
    {
        return new GetOtherMembersQuery(classSessionId, _accountId, BearerToken);
    }

    private void MembershipAnswers(MemberLookup answer)
    {
        _membership.Setup(client => client.FindMemberAsync(_accountId, BearerToken, It.IsAny<CancellationToken>())).ReturnsAsync(answer);
    }

    // Three seats, so a class session with three reservations is full and takes a waitlist entry
    private ClassSession Stored(params Guid[] reservedBy)
    {
        var classSession = new ClassSession(Guid.NewGuid(), new Capacity(3), Now.AddDays(1), new ClassSessionDetails(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(60)));
        foreach (Guid memberId in reservedBy)
        {
            classSession.Reserve(memberId, _clock);
        }

        _classSessions.Setup(repository => repository.GetByIdAsync(classSession.Id, It.IsAny<CancellationToken>())).ReturnsAsync(classSession);
        return classSession;
    }

    private GetOtherMembersQueryHandler Handler()
    {
        return new GetOtherMembersQueryHandler(_membership.Object, _classSessions.Object);
    }
}
