using BookingService.Application;
using BookingService.Domain;
using BookingService.Models;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace BookingService.Tests.Application;

/// <summary>
/// One class session by its id (#1293): what the MCP server's confirmation step names, the class type, the centre and the start.
/// Any class session, wherever its start: a member may hold a reservation on one outside the class schedule's window.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class GetClassSessionQueryHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);
    private static readonly Center Center = new(Guid.NewGuid(), "FitLife Center 1");
    private static readonly ClassType Spinning = new(Guid.NewGuid(), "Spinning");

    private readonly FakeTimeProvider _clock = new(Now);
    private readonly Mock<IClassSessionRepository> _classSessions = new();
    private readonly Mock<IReferenceDataRepository> _referenceData = new();

    [SetUp]
    public void StoreTheReferenceData()
    {
        _referenceData.Setup(repository => repository.ListCentersAsync(It.IsAny<CancellationToken>())).ReturnsAsync([Center]);
        _referenceData.Setup(repository => repository.ListClassTypesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([Spinning]);
    }

    [Test]
    public async Task Handle_AStoredClassSession_ReturnsItWithTheNamesOfItsCentreAndClassType()
    {
        // Arrange: two months ahead, outside the class schedule's window
        var classSession = new ClassSession(Guid.NewGuid(), new Capacity(3), Now.AddDays(60), new ClassSessionDetails(Center.Id, Spinning.Id, new Instructor("Mette"), TimeSpan.FromMinutes(45)));
        classSession.Reserve(Guid.NewGuid(), _clock);
        _classSessions.Setup(repository => repository.GetByIdAsync(classSession.Id, It.IsAny<CancellationToken>())).ReturnsAsync(classSession);

        // Act
        ClassSessionSummary? summary = await Handler().Handle(new GetClassSessionQuery(classSession.Id), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(summary, Is.EqualTo(ClassSessionSummary.Of(classSession, "FitLife Center 1", "Spinning")));
    }

    [Test]
    public async Task Handle_AnUnknownId_ReturnsNull()
    {
        // Act
        ClassSessionSummary? summary = await Handler().Handle(new GetClassSessionQuery(Guid.NewGuid()), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(summary, Is.Null);
    }

    private GetClassSessionQueryHandler Handler()
    {
        return new GetClassSessionQueryHandler(_classSessions.Object, _referenceData.Object);
    }
}
