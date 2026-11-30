using BookingService.Application;
using BookingService.Domain;
using BookingService.Models;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace BookingService.Tests.Application;

/// <summary>A member's upcoming reservations and waitlist entries, with the position on each waitlist (#265).</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // fresh mocks for every test, so no call counts carry over
public sealed class GetMyReservationsQueryHandlerTests
{
    private const string BearerToken = "the-members-token";
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Odense = Guid.NewGuid();
    private static readonly Guid Yoga = Guid.NewGuid();

    private readonly FakeTimeProvider _clock = new(Now);
    private readonly Mock<IMembershipClient> _membership = new();
    private readonly Mock<IClassSessionRepository> _classSessions = new();
    private readonly Mock<IReferenceDataRepository> _referenceData = new();
    private readonly Guid _accountId = Guid.NewGuid();
    private readonly Guid _memberId = Guid.NewGuid();

    [SetUp]
    public void TheNamesAreKnown()
    {
        _referenceData.Setup(repository => repository.ListCentersAsync(It.IsAny<CancellationToken>())).ReturnsAsync([new Center(Odense, "FitLife Odense")]);
        _referenceData.Setup(repository => repository.ListClassTypesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([new ClassType(Yoga, "Yoga")]);
    }

    [Test]
    public async Task Handle_WithAReservationAndAWaitlistEntry_ReturnsBothWithThePosition()
    {
        // Arrange: a seat on the first class session, second in line on the later, full one
        MembershipAnswers(MemberLookup.Found(_memberId, isActive: true));
        ClassSession reserved = ClassSessionAt(Now.AddDays(1));
        reserved.Reserve(_memberId, _clock);
        ClassSession full = ClassSessionAt(Now.AddDays(2));
        full.Reserve(Guid.NewGuid(), _clock);
        full.JoinWaitlist(Guid.NewGuid(), _clock);
        full.JoinWaitlist(_memberId, _clock);
        RepositoryHas(reserved, full);

        // Act
        MyReservations answer = await Handler().Handle(Query(), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(answer.IsMembershipUnavailable, Is.False);
            Assert.That(answer.Reservations, Is.EqualTo(new[] { new MyReservation(reserved.Id, "Yoga", "FitLife Odense", Now.AddDays(1)) }));
            Assert.That(answer.WaitlistEntries, Is.EqualTo(new[] { new MyWaitlistEntry(full.Id, "Yoga", "FitLife Odense", Now.AddDays(2), 2) }));
        });
    }

    [Test]
    public async Task Handle_OrdersEachListByStart()
    {
        // Arrange: the repository answers the later class session first
        MembershipAnswers(MemberLookup.Found(_memberId, isActive: true));
        ClassSession later = ClassSessionAt(Now.AddDays(3));
        later.Reserve(_memberId, _clock);
        ClassSession sooner = ClassSessionAt(Now.AddDays(1));
        sooner.Reserve(_memberId, _clock);
        RepositoryHas(later, sooner);

        // Act
        MyReservations answer = await Handler().Handle(Query(), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(answer.Reservations.Select(reservation => reservation.ClassSessionId), Is.EqualTo(new[] { sooner.Id, later.Id }));
    }

    [Test]
    public async Task Handle_AsksOnlyForClassSessionsThatStartAfterNow()
    {
        // Arrange
        MembershipAnswers(MemberLookup.Found(_memberId, isActive: false));
        RepositoryHas();

        // Act
        await Handler().Handle(Query(), CancellationToken.None).ConfigureAwait(false);

        // Assert: the member behind the token, and now from the injected clock; an inactive membership still asks
        _classSessions.Verify(repository => repository.GetUpcomingForMemberAsync(_memberId, Now, It.IsAny<CancellationToken>()), Times.Once);
        _membership.Verify(client => client.FindMemberAsync(_accountId, BearerToken, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task Handle_WhenTheAccountIsNotAMember_ReturnsEmptyListsAndNeverAsksTheRepository()
    {
        // Arrange
        MembershipAnswers(MemberLookup.NotAMember);

        // Act
        MyReservations answer = await Handler().Handle(Query(), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(answer.IsMembershipUnavailable, Is.False);
            Assert.That(answer.Reservations, Is.Empty);
            Assert.That(answer.WaitlistEntries, Is.Empty);
        });
        _classSessions.Verify(repository => repository.GetUpcomingForMemberAsync(It.IsAny<Guid>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Handle_WhenMembershipIsUnavailable_SaysSo()
    {
        // Arrange
        MembershipAnswers(MemberLookup.Unavailable);

        // Act
        MyReservations answer = await Handler().Handle(Query(), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(answer.IsMembershipUnavailable, Is.True);
        _classSessions.Verify(repository => repository.GetUpcomingForMemberAsync(It.IsAny<Guid>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Handle_WithAnUnknownCentreOrClassType_GivesAnEmptyName()
    {
        // Arrange
        MembershipAnswers(MemberLookup.Found(_memberId, isActive: true));
        var classSession = new ClassSession(Guid.NewGuid(), new Capacity(1), Now.AddDays(1), new ClassSessionDetails(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(60)));
        classSession.Reserve(_memberId, _clock);
        RepositoryHas(classSession);

        // Act
        MyReservations answer = await Handler().Handle(Query(), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(answer.Reservations.Single(), Is.EqualTo(new MyReservation(classSession.Id, "", "", Now.AddDays(1))));
    }

    private static ClassSession ClassSessionAt(DateTimeOffset start)
    {
        return new ClassSession(Guid.NewGuid(), new Capacity(1), start, new ClassSessionDetails(Odense, Yoga, new Instructor("Mette"), TimeSpan.FromMinutes(60)));
    }

    private GetMyReservationsQuery Query()
    {
        return new GetMyReservationsQuery(_accountId, BearerToken);
    }

    private void MembershipAnswers(MemberLookup answer)
    {
        _membership.Setup(client => client.FindMemberAsync(_accountId, BearerToken, It.IsAny<CancellationToken>())).ReturnsAsync(answer);
    }

    private void RepositoryHas(params ClassSession[] classSessions)
    {
        _classSessions.Setup(repository => repository.GetUpcomingForMemberAsync(_memberId, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>())).ReturnsAsync(classSessions);
    }

    private GetMyReservationsQueryHandler Handler()
    {
        return new GetMyReservationsQueryHandler(_membership.Object, _classSessions.Object, _referenceData.Object, _clock);
    }
}
