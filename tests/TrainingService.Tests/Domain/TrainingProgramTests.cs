using TrainingService.Domain;

namespace TrainingService.Tests.Domain;

/// <summary>
/// A PT-forløb (#1331): the personlig træner starts it with one member, and only that trainer adds its træningspas.
/// </summary>
public sealed class TrainingProgramTests
{
    private static readonly Guid MemberId = Guid.Parse("5b1e2c3d-4f5a-4b6c-9d7e-8f9a0b1c2d3e");
    private static readonly Guid TrainerId = Guid.Parse("9c8b7a6d-5e4f-4a3b-8c2d-1e0f9a8b7c6d");
    private static readonly Guid OtherTrainerId = Guid.Parse("1a2b3c4d-5e6f-4a7b-8c9d-0e1f2a3b4c5d");
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);

    [Test]
    public void Start_WithAMember_IsTheTrainersFromNowWithoutTrainingSessions()
    {
        // Act
        var program = TrainingProgram.Start(MemberId, TrainerId, Now);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(program.MemberId, Is.EqualTo(MemberId));
            Assert.That(program.TrainerId, Is.EqualTo(TrainerId));
            Assert.That(program.StartedAt, Is.EqualTo(Now));
            Assert.That(program.Sessions, Is.Empty);
        });
    }

    [Test]
    public void Start_WithoutAMemberOrATrainer_IsRefused()
    {
        // Act and assert: a PT-forløb is always one member's, with one trainer
        Assert.Multiple(() =>
        {
            Assert.Throws<ArgumentException>(() => TrainingProgram.Start(Guid.Empty, TrainerId, Now));
            Assert.Throws<ArgumentException>(() => TrainingProgram.Start(MemberId, Guid.Empty, Now));
        });
    }

    [Test]
    public void AddSession_ByItsTrainer_IsInTheProgram()
    {
        // Arrange
        var program = TrainingProgram.Start(MemberId, TrainerId, Now);
        var sessionId = Guid.NewGuid();

        // Act
        AddSessionResult result = program.AddSession(sessionId, TrainerId, Now.AddDays(2));

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(AddSessionResult.Added));
            Assert.That(program.Sessions.Select(session => (session.Id, session.Start)), Is.EqualTo(new[] { (sessionId, Now.AddDays(2)) }));
        });
    }

    [Test]
    public void AddSession_ByAnotherTrainer_IsRefusedAndNothingIsAdded()
    {
        // Arrange
        var program = TrainingProgram.Start(MemberId, TrainerId, Now);

        // Act
        AddSessionResult result = program.AddSession(Guid.NewGuid(), OtherTrainerId, Now.AddDays(2));

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(AddSessionResult.NotTheTrainer));
            Assert.That(program.Sessions, Is.Empty);
        });
    }

    [Test]
    public void Sessions_AddedOutOfOrder_AreListedByStart()
    {
        // Arrange
        var program = TrainingProgram.Start(MemberId, TrainerId, Now);
        program.AddSession(Guid.NewGuid(), TrainerId, Now.AddDays(7));
        program.AddSession(Guid.NewGuid(), TrainerId, Now.AddDays(-3));

        // Act
        IEnumerable<DateTimeOffset> starts = program.Sessions.Select(session => session.Start);

        // Assert
        Assert.That(starts, Is.EqualTo(new[] { Now.AddDays(-3), Now.AddDays(7) }));
    }
}
