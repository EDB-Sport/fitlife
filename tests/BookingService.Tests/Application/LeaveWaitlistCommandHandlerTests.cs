using BookingService.Application;
using BookingService.Domain;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace BookingService.Tests.Application;

/// <summary>A member leaves the waitlist of a class session: Membership first, then the class session decides (#264).</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // fresh mocks for every test, so no call counts carry over
public sealed class LeaveWaitlistCommandHandlerTests
{
    private const string BearerToken = "the-members-token";
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(Now);
    private readonly Mock<IMembershipClient> _membership = new();
    private readonly Mock<IClassSessionRepository> _classSessions = new();
    private readonly Guid _accountId = Guid.NewGuid();

    [SetUp]
    public void EverySaveSucceeds()
    {
        _classSessions.Setup(repository => repository.SaveAsync(It.IsAny<ClassSession>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
    }

    [Test]
    public async Task Handle_WhenTheMemberIsOnTheWaitlist_RemovesTheEntryAndSavesOnce()
    {
        // Arrange: the member is the second of two waiters
        var memberId = Guid.NewGuid();
        MembershipAnswers(MemberLookup.Found(memberId, isActive: true));
        ClassSession classSession = StoredWithWaitlist(Guid.NewGuid(), memberId);

        // Act
        LeaveWaitlistOutcome outcome = await Handler().Handle(Command(classSession.Id), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(outcome, Is.EqualTo(LeaveWaitlistOutcome.Left));
            Assert.That(classSession.Waitlist.Select(waitlistEntry => waitlistEntry.MemberId), Has.No.Member(memberId));
            _classSessions.Verify(repository => repository.SaveAsync(classSession, It.IsAny<CancellationToken>()), Times.Once);
            _membership.Verify(client => client.FindMemberAsync(_accountId, BearerToken, It.IsAny<CancellationToken>()), Times.Once);
        });
    }

    [Test]
    public async Task Handle_WhenTheMemberIsNotOnTheWaitlist_SaysNotFoundAndSavesNothing()
    {
        // Arrange: someone else waits
        MembershipAnswers(MemberLookup.Found(Guid.NewGuid(), isActive: true));
        ClassSession classSession = StoredWithWaitlist(Guid.NewGuid());

        // Act
        LeaveWaitlistOutcome outcome = await Handler().Handle(Command(classSession.Id), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(outcome, Is.EqualTo(LeaveWaitlistOutcome.NoWaitlistEntry));
        _classSessions.Verify(repository => repository.SaveAsync(It.IsAny<ClassSession>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Handle_WhenTheMembershipIsNotActive_StillLeaves()
    {
        // Arrange: a paused membership may still leave the waitlist
        var memberId = Guid.NewGuid();
        MembershipAnswers(MemberLookup.Found(memberId, isActive: false));
        ClassSession classSession = StoredWithWaitlist(memberId);

        // Act
        LeaveWaitlistOutcome outcome = await Handler().Handle(Command(classSession.Id), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(outcome, Is.EqualTo(LeaveWaitlistOutcome.Left));
            Assert.That(classSession.Waitlist, Is.Empty);
            _classSessions.Verify(repository => repository.SaveAsync(classSession, It.IsAny<CancellationToken>()), Times.Once);
        });
    }

    [Test]
    public async Task Handle_BeforeAPauseThatCoversTheClassSession_StillLeaves()
    {
        // Arrange: the class session starts on 25 November, inside a pause period that starts tomorrow (#537)
        var memberId = Guid.NewGuid();
        MembershipAnswers(MemberLookup.Found(memberId, isActive: true, new DateOnly(2026, 11, 25), new DateOnly(2026, 11, 30)));
        ClassSession classSession = StoredWithWaitlist(memberId);

        // Act
        LeaveWaitlistOutcome outcome = await Handler().Handle(Command(classSession.Id), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(outcome, Is.EqualTo(LeaveWaitlistOutcome.Left));
            Assert.That(classSession.Waitlist, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenMembershipIsUnavailable_SaysSoAndSavesNothing()
    {
        // Arrange
        MembershipAnswers(MemberLookup.Unavailable);

        // Act
        LeaveWaitlistOutcome outcome = await Handler().Handle(Command(Guid.NewGuid()), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(outcome, Is.EqualTo(LeaveWaitlistOutcome.MembershipUnavailable));
        _classSessions.Verify(repository => repository.SaveAsync(It.IsAny<ClassSession>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private LeaveWaitlistCommand Command(Guid classSessionId)
    {
        return new LeaveWaitlistCommand(classSessionId, _accountId, BearerToken);
    }

    private void MembershipAnswers(MemberLookup answer)
    {
        _membership.Setup(client => client.FindMemberAsync(_accountId, BearerToken, It.IsAny<CancellationToken>())).ReturnsAsync(answer);
    }

    private ClassSession StoredWithWaitlist(params Guid[] waitingMemberIds)
    {
        var classSession = new ClassSession(Guid.NewGuid(), new Capacity(1), Now.AddDays(1), new ClassSessionDetails(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(60)));
        classSession.Reserve(Guid.NewGuid(), _clock);
        foreach (Guid waitingMemberId in waitingMemberIds)
        {
            classSession.JoinWaitlist(waitingMemberId, _clock);
        }

        _classSessions.Setup(repository => repository.GetByIdAsync(classSession.Id, It.IsAny<CancellationToken>())).ReturnsAsync(classSession);
        return classSession;
    }

    private LeaveWaitlistCommandHandler Handler()
    {
        return new LeaveWaitlistCommandHandler(_membership.Object, _classSessions.Object);
    }
}
