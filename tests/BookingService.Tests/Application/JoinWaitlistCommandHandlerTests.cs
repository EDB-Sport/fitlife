using System.Globalization;
using BookingService.Application;
using BookingService.Domain;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace BookingService.Tests.Application;

/// <summary>A member joins the waitlist of a full class session: Membership first, then the class session decides (#263).</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // fresh mocks for every test, so no call counts carry over
public sealed class JoinWaitlistCommandHandlerTests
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
    public async Task Handle_WhenTheClassSessionIsFull_AddsTheMemberAndReturnsThePosition()
    {
        // Arrange: someone already waits, and only the injected clock says the waitlist is still open (3 hours before start)
        var memberId = Guid.NewGuid();
        MembershipAnswers(MemberLookup.Found(memberId, isActive: true));
        ClassSession classSession = Stored(startTime: Now.AddHours(3));
        classSession.Reserve(Guid.NewGuid(), _clock);
        classSession.JoinWaitlist(Guid.NewGuid(), _clock);

        // Act
        JoinWaitlistResult result = await Handler().Handle(Command(classSession.Id), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(new JoinWaitlistResult(JoinWaitlistOutcome.Answered, WaitlistResult.Joined, Position: 2)));
            Assert.That(classSession.Waitlist[1].MemberId, Is.EqualTo(memberId), "the waitlist entry holds the member id, not the account id");
            _classSessions.Verify(repository => repository.SaveAsync(classSession, It.IsAny<CancellationToken>()), Times.Once);
            _membership.Verify(client => client.FindMemberAsync(_accountId, BearerToken, It.IsAny<CancellationToken>()), Times.Once);
        });
    }

    [Test]
    public async Task Handle_WhenTheMembershipIsNotActive_IsRejectedAndNeverLoadsTheClassSession()
    {
        // Arrange
        MembershipAnswers(MemberLookup.Found(Guid.NewGuid(), isActive: false));

        // Act
        JoinWaitlistResult result = await Handler().Handle(Command(Guid.NewGuid()), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(result.Outcome, Is.EqualTo(JoinWaitlistOutcome.MembershipNotActive));
        _classSessions.Verify(repository => repository.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Handle_WhenNotAMember_IsRejectedAndNeverLoadsTheClassSession()
    {
        // Arrange
        MembershipAnswers(MemberLookup.NotAMember);

        // Act
        JoinWaitlistResult result = await Handler().Handle(Command(Guid.NewGuid()), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(result.Outcome, Is.EqualTo(JoinWaitlistOutcome.MembershipNotActive));
        _classSessions.Verify(repository => repository.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Handle_WhenTheAggregateRejects_PassesTheResultOnAndSavesNothing()
    {
        // Arrange: a seat is free, so the class session says ClassSessionNotFull
        MembershipAnswers(MemberLookup.Found(Guid.NewGuid(), isActive: true));
        ClassSession classSession = Stored(startTime: Now.AddDays(1));

        // Act
        JoinWaitlistResult result = await Handler().Handle(Command(classSession.Id), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That((result.Outcome, result.Waitlist), Is.EqualTo((JoinWaitlistOutcome.Answered, WaitlistResult.ClassSessionNotFull)));
        _classSessions.Verify(repository => repository.SaveAsync(It.IsAny<ClassSession>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Handle_WhenMembershipIsUnavailable_SaysSoAndSavesNothing()
    {
        // Arrange
        MembershipAnswers(MemberLookup.Unavailable);

        // Act
        JoinWaitlistResult result = await Handler().Handle(Command(Guid.NewGuid()), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(result.Outcome, Is.EqualTo(JoinWaitlistOutcome.MembershipUnavailable));
        _classSessions.Verify(repository => repository.SaveAsync(It.IsAny<ClassSession>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Handle_WhenTheClassSessionIsUnknown_SaysNotFound()
    {
        // Arrange
        MembershipAnswers(MemberLookup.Found(Guid.NewGuid(), isActive: true));

        // Act
        JoinWaitlistResult result = await Handler().Handle(Command(Guid.NewGuid()), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(result.Outcome, Is.EqualTo(JoinWaitlistOutcome.ClassSessionNotFound));
    }

    // The class session starts on 25 November 2026 (UTC); the pause period is both days included (#537)
    [TestCase("2026-11-25", "2026-11-30")] // the first day of the period
    [TestCase("2026-11-20", "2026-11-25")] // the last day of the period
    public async Task Handle_WhenTheClassSessionStartsInsideThePausePeriod_IsRejectedAndSavesNothing(string pausedFrom, string pausedTo)
    {
        // Arrange: a full class session; the pause has not started on the first day's case, so the membership is still active today
        MembershipAnswers(MemberLookup.Found(Guid.NewGuid(), isActive: true, DateOnly.Parse(pausedFrom, CultureInfo.InvariantCulture), DateOnly.Parse(pausedTo, CultureInfo.InvariantCulture)));
        ClassSession classSession = Stored(startTime: Now.AddDays(1));
        classSession.Reserve(Guid.NewGuid(), _clock);

        // Act
        JoinWaitlistResult result = await Handler().Handle(Command(classSession.Id), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.Outcome, Is.EqualTo(JoinWaitlistOutcome.MembershipNotActive));
            Assert.That(classSession.Waitlist, Is.Empty);
            _classSessions.Verify(repository => repository.SaveAsync(It.IsAny<ClassSession>(), It.IsAny<CancellationToken>()), Times.Never);
        });
    }

    [TestCase("2026-11-26", "2026-11-30")] // the class session starts the day before the period
    [TestCase("2026-11-20", "2026-11-24")] // the class session starts the day after the period
    public async Task Handle_WhenTheClassSessionStartsOutsideThePausePeriod_AddsTheMember(string pausedFrom, string pausedTo)
    {
        // Arrange
        MembershipAnswers(MemberLookup.Found(Guid.NewGuid(), isActive: true, DateOnly.Parse(pausedFrom, CultureInfo.InvariantCulture), DateOnly.Parse(pausedTo, CultureInfo.InvariantCulture)));
        ClassSession classSession = Stored(startTime: Now.AddDays(1));
        classSession.Reserve(Guid.NewGuid(), _clock);

        // Act
        JoinWaitlistResult result = await Handler().Handle(Command(classSession.Id), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(result, Is.EqualTo(new JoinWaitlistResult(JoinWaitlistOutcome.Answered, WaitlistResult.Joined, Position: 1)));
    }

    private JoinWaitlistCommand Command(Guid classSessionId)
    {
        return new JoinWaitlistCommand(classSessionId, _accountId, BearerToken);
    }

    private void MembershipAnswers(MemberLookup answer)
    {
        _membership.Setup(client => client.FindMemberAsync(_accountId, BearerToken, It.IsAny<CancellationToken>())).ReturnsAsync(answer);
    }

    private ClassSession Stored(DateTimeOffset startTime)
    {
        var classSession = new ClassSession(Guid.NewGuid(), new Capacity(1), startTime, new ClassSessionDetails(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(60)));
        _classSessions.Setup(repository => repository.GetByIdAsync(classSession.Id, It.IsAny<CancellationToken>())).ReturnsAsync(classSession);
        return classSession;
    }

    private JoinWaitlistCommandHandler Handler()
    {
        return new JoinWaitlistCommandHandler(_membership.Object, _classSessions.Object, _clock);
    }
}
