using TrainingService.Domain;

namespace TrainingService.Tests.Domain;

/// <summary>
/// A personlig træner sees their members in two lists, active and former (#1115). A PT-forløb is active while it started, or
/// has a træningspas, less than four weeks ago or ahead of now; a coming træningspas always keeps it active. Otherwise it is
/// former.
/// </summary>
public sealed class TrainingProgramActiveTests
{
    private static readonly Guid MemberId = Guid.Parse("5b1e2c3d-4f5a-4b6c-9d7e-8f9a0b1c2d3e");
    private static readonly Guid TrainerId = Guid.Parse("9c8b7a6d-5e4f-4a3b-8c2d-1e0f9a8b7c6d");
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset LongAgo = Now.AddDays(-90);

    [Test]
    public void IsActive_JustStartedWithoutTrainingSessions_IsActive()
    {
        // Arrange
        var program = TrainingProgram.Start(MemberId, TrainerId, Now.AddDays(-3));

        // Act
        bool active = program.IsActive(Now);

        // Assert
        Assert.That(active, Is.True);
    }

    [Test]
    public void IsActive_StartedLongAgoWithAComingTrainingSession_IsActive()
    {
        // Arrange
        TrainingProgram program = StartedLongAgoWith(Now.AddDays(10));

        // Act
        bool active = program.IsActive(Now);

        // Assert
        Assert.That(active, Is.True);
    }

    [Test]
    public void IsActive_WithATrainingSessionLessThanFourWeeksAgo_IsActive()
    {
        // Arrange
        TrainingProgram program = StartedLongAgoWith(Now.AddDays(-27));

        // Act
        bool active = program.IsActive(Now);

        // Assert
        Assert.That(active, Is.True);
    }

    [Test]
    public void IsActive_WithTheLastTrainingSessionFourWeeksAgo_IsFormer()
    {
        // Arrange
        TrainingProgram program = StartedLongAgoWith(LongAgo.AddDays(7), Now.AddDays(-28));

        // Act
        bool active = program.IsActive(Now);

        // Assert
        Assert.That(active, Is.False);
    }

    [Test]
    public void IsActive_StartedFourWeeksAgoWithoutTrainingSessions_IsFormer()
    {
        // Arrange
        var program = TrainingProgram.Start(MemberId, TrainerId, Now.AddDays(-28));

        // Act
        bool active = program.IsActive(Now);

        // Assert
        Assert.That(active, Is.False);
    }

    private static TrainingProgram StartedLongAgoWith(params DateTimeOffset[] sessionStarts)
    {
        return TrainingProgram.Restore(MemberId, TrainerId, LongAgo, [.. sessionStarts.Select(start => new TrainingSession(Guid.NewGuid(), start))], version: 1);
    }
}
