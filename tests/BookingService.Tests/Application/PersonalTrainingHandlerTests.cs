using BookingService.Application;
using BookingService.Domain;
using BookingService.Models;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace BookingService.Tests.Application;

/// <summary>Scheduling personal training, and its capacity (#1144).</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class PersonalTrainingHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly Center Center = new(Guid.NewGuid(), "FitLife Center 1");
    private static readonly ClassType PersonalTrainingType = new(PersonalTraining.ClassTypeId, "Personlig træning");
    private static readonly ScheduleClassSessionCommand Valid = new(Center.Id, PersonalTraining.ClassTypeId, "Mette", Now.AddDays(1), DurationMinutes: 30, Capacity: 1, Staff.Admin);

    private readonly FakeTimeProvider _clock = new(Now);
    private readonly Mock<IClassSessionRepository> _classSessions = new();
    private readonly Mock<IReferenceDataRepository> _referenceData = new();

    [SetUp]
    public void StoreTheReferenceData()
    {
        _referenceData.Setup(repository => repository.ListCentersAsync(It.IsAny<CancellationToken>())).ReturnsAsync([Center]);
        _referenceData.Setup(repository => repository.ListClassTypesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([PersonalTrainingType]);
        _classSessions.Setup(repository => repository.ListByInstructorAsync(It.IsAny<string>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
    }

    [TestCase(60, 1)]
    [TestCase(30, 2)]
    public async Task Schedule_WithoutItsShape_IsRejectedAndNothingIsRead(int minutes, int seats)
    {
        // Act
        ScheduleClassSessionResult result = await Schedule().Handle(Valid with { DurationMinutes = minutes, Capacity = seats }, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That((result.Outcome, _classSessions.Invocations.Count), Is.EqualTo((ScheduleClassSessionOutcome.PersonalTrainingShape, 0)));
    }

    [Test]
    public async Task Schedule_WithItsShape_IsScheduledAndSaysSo()
    {
        // Act
        ScheduleClassSessionResult result = await Schedule().Handle(Valid, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That((result.Outcome, result.ClassSession?.IsPersonalTraining), Is.EqualTo((ScheduleClassSessionOutcome.Scheduled, true)));
    }

    [Test]
    public async Task ChangeCapacity_IsRejectedAndNothingIsSaved()
    {
        // Arrange
        var details = new ClassSessionDetails(Center.Id, PersonalTraining.ClassTypeId, new Instructor("Mette"), TimeSpan.FromMinutes(30));
        var classSession = new ClassSession(Guid.NewGuid(), new Capacity(1), Now.AddDays(1), details);
        _classSessions.Setup(repository => repository.GetByIdAsync(classSession.Id, It.IsAny<CancellationToken>())).ReturnsAsync(classSession);
        var handler = new ChangeClassSessionCapacityCommandHandler(_classSessions.Object, _clock);

        // Act
        ChangeClassSessionCapacityOutcome outcome = await handler.Handle(new ChangeClassSessionCapacityCommand(classSession.Id, 2, Staff.Admin), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(outcome, Is.EqualTo(ChangeClassSessionCapacityOutcome.PersonalTrainingShape));
        _classSessions.Verify(repository => repository.SaveAsync(It.IsAny<ClassSession>(), It.IsAny<IReadOnlyList<PendingEvent>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private ScheduleClassSessionCommandHandler Schedule()
    {
        return new ScheduleClassSessionCommandHandler(_classSessions.Object, _referenceData.Object, _clock);
    }
}
