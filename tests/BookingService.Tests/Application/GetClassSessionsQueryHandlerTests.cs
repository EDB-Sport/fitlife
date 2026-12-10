using BookingService.Application;
using BookingService.Domain;
using BookingService.Models;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace BookingService.Tests.Application;

/// <summary>The class schedule: a window of days, today and the next 27 unless the caller names them (#254, #1205).</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class GetClassSessionsQueryHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);
    private static readonly Center Center = new(Guid.NewGuid(), "FitLife Center 1");
    private static readonly ClassType Yoga = new(Guid.NewGuid(), "Yoga");
    private static readonly ClassType Spinning = new(Guid.NewGuid(), "Spinning");

    private readonly FakeTimeProvider _clock = new(Now);
    private readonly Mock<IClassSessionRepository> _classSessions = new();
    private readonly Mock<IReferenceDataRepository> _referenceData = new();

    [SetUp]
    public void StoreTheReferenceData()
    {
        _referenceData.Setup(repository => repository.ListCentersAsync(It.IsAny<CancellationToken>())).ReturnsAsync([Center]);
        _referenceData.Setup(repository => repository.ListClassTypesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([Yoga, Spinning]);
    }

    [Test]
    public async Task Handle_WithReservations_ReturnsCapacityMinusReservationsAsFreeSeats()
    {
        // Arrange
        ClassSession classSession = ClassSessionIn(Center.Id, capacity: 3);
        classSession.Reserve(Guid.NewGuid(), _clock);
        Stored(classSession);

        // Act
        GetClassSessionsResult result = await Handler().Handle(new GetClassSessionsQuery(CenterId: null), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(result.ClassSessions.Single().FreeSeats, Is.EqualTo(2));
    }

    [Test]
    public async Task Handle_WithoutAWindow_AsksForTodayAndTheNext27Days()
    {
        // Arrange
        Stored();

        // Act
        await Handler().Handle(new GetClassSessionsQuery(CenterId: null), CancellationToken.None).ConfigureAwait(false);

        // Assert: from today's start, which is before now, so from just after now (a class session starting this instant
        // is not upcoming); to the start of the 28th day
        _classSessions.Verify(
            repository => repository.ListInWindowAsync(null, null, Now.AddMilliseconds(1), new DateTimeOffset(2026, 12, 22, 0, 0, 0, TimeSpan.Zero), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Test]
    public async Task Handle_WithFromAndTo_AsksForThoseDays()
    {
        // Arrange
        Stored();

        // Act
        await Handler().Handle(new GetClassSessionsQuery(CenterId: null, From: new DateOnly(2026, 12, 4), To: new DateOnly(2026, 12, 6)), CancellationToken.None).ConfigureAwait(false);

        // Assert: midnight to midnight, the last day included
        _classSessions.Verify(
            repository => repository.ListInWindowAsync(
                null,
                null,
                new DateTimeOffset(2026, 12, 4, 0, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2026, 12, 7, 0, 0, 0, TimeSpan.Zero),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Test]
    public async Task Handle_WithFromButNoTo_AsksForTheNext28DaysFromThatDay()
    {
        // Arrange
        Stored();

        // Act
        await Handler().Handle(new GetClassSessionsQuery(CenterId: null, From: new DateOnly(2026, 12, 4)), CancellationToken.None).ConfigureAwait(false);

        // Assert
        _classSessions.Verify(
            repository => repository.ListInWindowAsync(
                null,
                null,
                new DateTimeOffset(2026, 12, 4, 0, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Test]
    public async Task Handle_WhenToIsBeforeFrom_IsRejectedAndReadsNothing()
    {
        // Act
        GetClassSessionsResult result = await Handler().Handle(
            new GetClassSessionsQuery(CenterId: null, From: new DateOnly(2026, 12, 10), To: new DateOnly(2026, 12, 9)),
            CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(result.Outcome, Is.EqualTo(GetClassSessionsOutcome.WindowEndsBeforeStart));
        _classSessions.VerifyNoOtherCalls();
    }

    [Test]
    public async Task Handle_WhenTheWindowIsLongerThan62Days_IsRejectedAndReadsNothing()
    {
        // Act: the 1st of December to the 1st of February is 63 days
        GetClassSessionsResult result = await Handler().Handle(
            new GetClassSessionsQuery(CenterId: null, From: new DateOnly(2026, 12, 1), To: new DateOnly(2027, 2, 1)),
            CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(result.Outcome, Is.EqualTo(GetClassSessionsOutcome.WindowTooLong));
        _classSessions.VerifyNoOtherCalls();
    }

    [Test]
    public async Task Handle_WithAClassType_AsksTheRepositoryForIt()
    {
        // Arrange: the Holdtype filter is the MongoDB query's (#1205)
        Stored();

        // Act
        await Handler().Handle(new GetClassSessionsQuery(CenterId: null, ClassTypeId: Yoga.Id), CancellationToken.None).ConfigureAwait(false);

        // Assert
        _classSessions.Verify(
            repository => repository.ListInWindowAsync(null, Yoga.Id, Now.AddMilliseconds(1), new DateTimeOffset(2026, 12, 22, 0, 0, 0, TimeSpan.Zero), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Test]
    public async Task Handle_ReturnsTheNamesAndDetails()
    {
        // Arrange
        ClassSession classSession = ClassSessionIn(Center.Id, capacity: 3);
        Stored(classSession);

        // Act
        GetClassSessionsResult result = await Handler().Handle(new GetClassSessionsQuery(CenterId: null), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(result.ClassSessions, Is.EqualTo(new[]
        {
            new ClassSessionSummary(classSession.Id, Center.Id, "FitLife Center 1", Yoga.Id, "Yoga", "Mette", classSession.StartTime, DurationMinutes: 45, Capacity: 3, FreeSeats: 3, IsCancelled: false),
        }));
    }

    [Test]
    public async Task Handle_WhenTheCentreIsNotInTheReferenceData_ReturnsAnEmptyName()
    {
        // Arrange
        Stored(ClassSessionIn(Guid.NewGuid(), capacity: 3));

        // Act
        GetClassSessionsResult result = await Handler().Handle(new GetClassSessionsQuery(CenterId: null), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(result.ClassSessions.Single().CenterName, Is.Empty);
    }

    private static ClassSession ClassSessionIn(Guid centerId, int capacity, Guid? classTypeId = null)
    {
        return new ClassSession(Guid.NewGuid(), new Capacity(capacity), Now.AddDays(1), new ClassSessionDetails(centerId, classTypeId ?? Yoga.Id, new Instructor("Mette"), TimeSpan.FromMinutes(45)));
    }

    private void Stored(params ClassSession[] classSessions)
    {
        _classSessions.Setup(repository => repository.ListInWindowAsync(It.IsAny<Guid?>(), It.IsAny<Guid?>(), It.IsAny<DateTimeOffset>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>())).ReturnsAsync(classSessions);
    }

    private GetClassSessionsQueryHandler Handler()
    {
        return new GetClassSessionsQueryHandler(_classSessions.Object, _referenceData.Object, _clock);
    }
}
