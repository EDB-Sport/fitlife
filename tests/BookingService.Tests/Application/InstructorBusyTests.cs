using BookingService.Application;
using BookingService.Domain;
using BookingService.Models;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace BookingService.Tests.Application;

/// <summary>A Træner leads one class session at a time, and changes only their own (#1143). Nothing is saved when refused.</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // fresh mocks for every test, so no call counts carry over
public sealed class InstructorBusyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly StaffAccount Mette = new("mettes-account", IsAdmin: false);
    private static readonly Center Center = new(Guid.NewGuid(), "FitLife Center Aarhus");
    private static readonly ClassType Yoga = new(Guid.NewGuid(), "Yoga");

    private readonly FakeTimeProvider _clock = new(Now);
    private readonly Mock<IClassSessionRepository> _classSessions = new();

    [SetUp]
    public void NobodyLeadsAnything()
    {
        _classSessions.Setup(repository => repository.ListByInstructorAsync(It.IsAny<string>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
    }

    [Test]
    public async Task Schedule_WhenTheInstructorLeadsAnother_IsInstructorBusy()
    {
        // Arrange
        StoredFor(Mette, LedBy(Mette, Now.AddDays(1).AddMinutes(30)));

        // Act
        ScheduleClassSessionResult result = await ScheduleAsync(Mette).ConfigureAwait(false);

        // Assert
        Assert.That(result.Outcome, Is.EqualTo(ScheduleClassSessionOutcome.InstructorBusy));
        _classSessions.Verify(repository => repository.AddAsync(It.IsAny<ClassSession>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Schedule_WithNoAccount_IsNeverBusy()
    {
        // Act: an Admin chose no Træner, so there is nobody to compare with
        ScheduleClassSessionResult result = await ScheduleAsync(Staff.Admin).ConfigureAwait(false);

        // Assert
        Assert.That(result.Outcome, Is.EqualTo(ScheduleClassSessionOutcome.Scheduled));
        _classSessions.Verify(repository => repository.ListByInstructorAsync(It.IsAny<string>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Move_OntoTheInstructorsOther_IsInstructorBusyEvenForAnAdmin()
    {
        // Arrange
        ClassSession moved = LedBy(Mette, Now.AddDays(1));
        ClassSession other = LedBy(Mette, Now.AddDays(2));
        StoredFor(Mette, moved, other);
        _classSessions.Setup(repository => repository.GetByIdAsync(moved.Id, It.IsAny<CancellationToken>())).ReturnsAsync(moved);
        var handler = new ChangeClassSessionStartCommandHandler(_classSessions.Object, _clock);

        // Act
        ChangeClassSessionStartOutcome outcome = await handler.Handle(new ChangeClassSessionStartCommand(moved.Id, other.StartTime, Staff.Admin), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(outcome, Is.EqualTo(ChangeClassSessionStartOutcome.InstructorBusy));
        _classSessions.Verify(repository => repository.SaveAsync(It.IsAny<ClassSession>(), It.IsAny<IReadOnlyList<PendingEvent>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private Task<ScheduleClassSessionResult> ScheduleAsync(StaffAccount by)
    {
        var referenceData = new Mock<IReferenceDataRepository>();
        referenceData.Setup(repository => repository.ListCentersAsync(It.IsAny<CancellationToken>())).ReturnsAsync([Center]);
        referenceData.Setup(repository => repository.ListClassTypesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([Yoga]);
        var handler = new ScheduleClassSessionCommandHandler(_classSessions.Object, referenceData.Object, _clock);
        var command = new ScheduleClassSessionCommand(Center.Id, Yoga.Id, "Mette", Now.AddDays(1), DurationMinutes: 60, Capacity: 20, by);
        return handler.Handle(command, CancellationToken.None);
    }

    private void StoredFor(StaffAccount instructor, params ClassSession[] classSessions)
    {
        _classSessions.Setup(repository => repository.ListByInstructorAsync(instructor.AccountId, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>())).ReturnsAsync(classSessions);
    }

    private static ClassSession LedBy(StaffAccount instructor, DateTimeOffset start)
    {
        var details = new ClassSessionDetails(Center.Id, Yoga.Id, new Instructor("Mette", instructor.AccountId), TimeSpan.FromMinutes(60));
        return new ClassSession(Guid.NewGuid(), new Capacity(2), start, details);
    }
}
