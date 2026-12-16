using TrainingService.Domain;

namespace TrainingService.Tests.Domain;

/// <summary>
/// After a træningspas its personlige træner writes its træningsdata and helbredsdata (#1113). Only the PT-forløb's trainer
/// writes, and helbredsdata only while the member's Samtykke to that trainer is given.
/// </summary>
public sealed class TrainingSessionDataTests
{
    private static readonly Guid MemberId = Guid.Parse("5b1e2c3d-4f5a-4b6c-9d7e-8f9a0b1c2d3e");
    private static readonly Guid TrainerId = Guid.Parse("9c8b7a6d-5e4f-4a3b-8c2d-1e0f9a8b7c6d");
    private static readonly Guid OtherTrainerId = Guid.Parse("1a2b3c4d-5e6f-4a7b-8c9d-0e1f2a3b4c5d");
    private static readonly Guid SessionId = Guid.Parse("7e6d5c4b-3a29-4817-a6b5-c4d3e2f1a0b9");
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);

    private static readonly TrainingData SquatsAndNotes =
        TrainingData.Of([new Exercise("Squat", Sets: 3, Repetitions: 8, Load: 60m)], "Dybere i bunden næste gang")
        ?? throw new InvalidOperationException("A complete exercise is træningsdata.");

    private static readonly HealthData PulseAndWeight = HealthData.Of(pulse: 142, weight: 81.5m) ?? throw new InvalidOperationException("A pulse and a weight are helbredsdata.");

    [Test]
    public void RecordTrainingData_ByItsTrainer_IsOnTheTrainingSession()
    {
        // Arrange
        TrainingProgram program = AProgramWithASession();

        // Act
        RecordDataResult result = program.RecordTrainingData(SessionId, TrainerId, SquatsAndNotes);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(RecordDataResult.Recorded));
            Assert.That(program.Sessions.Single().TrainingData, Is.EqualTo(SquatsAndNotes));
        });
    }

    [Test]
    public void RecordTrainingData_ByAnotherTrainer_IsRefusedAndNothingIsRecorded()
    {
        // Arrange
        TrainingProgram program = AProgramWithASession();

        // Act
        RecordDataResult result = program.RecordTrainingData(SessionId, OtherTrainerId, SquatsAndNotes);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(RecordDataResult.NotTheTrainer));
            Assert.That(program.Sessions.Single().TrainingData, Is.Null);
        });
    }

    [Test]
    public void RecordTrainingData_ForATrainingSessionNotInTheProgram_IsRefused()
    {
        // Arrange
        TrainingProgram program = AProgramWithASession();

        // Act
        RecordDataResult result = program.RecordTrainingData(Guid.NewGuid(), TrainerId, SquatsAndNotes);

        // Assert
        Assert.That(result, Is.EqualTo(RecordDataResult.SessionNotFound));
    }

    [Test]
    public void RecordHealthData_WithTheMembersSamtykkeToTheTrainer_IsOnTheTrainingSession()
    {
        // Arrange
        TrainingProgram program = AProgramWithASession();
        var consent = Consent.Give(MemberId, TrainerId, Now);

        // Act
        RecordDataResult result = program.RecordHealthData(SessionId, TrainerId, PulseAndWeight, consent);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(RecordDataResult.Recorded));
            Assert.That(program.Sessions.Single().HealthData, Is.EqualTo(PulseAndWeight));
        });
    }

    [Test]
    public void RecordHealthData_WithoutASamtykke_IsRefusedAndNothingIsRecorded()
    {
        // Arrange
        TrainingProgram program = AProgramWithASession();

        // Act
        RecordDataResult result = program.RecordHealthData(SessionId, TrainerId, PulseAndWeight, consent: null);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(RecordDataResult.ConsentNotGiven));
            Assert.That(program.Sessions.Single().HealthData, Is.Null);
        });
    }

    [Test]
    public void RecordHealthData_AfterTheSamtykkeIsWithdrawn_IsRefused()
    {
        // Arrange
        TrainingProgram program = AProgramWithASession();
        var consent = Consent.Give(MemberId, TrainerId, Now);
        consent.Withdraw(Now.AddMinutes(5));

        // Act
        RecordDataResult result = program.RecordHealthData(SessionId, TrainerId, PulseAndWeight, consent);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(RecordDataResult.ConsentNotGiven));
            Assert.That(program.Sessions.Single().HealthData, Is.Null);
        });
    }

    [Test]
    public void RecordHealthData_WithASamtykkeToAnotherTrainerOrFromAnotherMember_IsRefused()
    {
        // Arrange: a Samtykke names one member and one trainer, and covers only that pair
        TrainingProgram program = AProgramWithASession();
        var toAnotherTrainer = Consent.Give(MemberId, OtherTrainerId, Now);
        var fromAnotherMember = Consent.Give(Guid.NewGuid(), TrainerId, Now);

        // Act
        RecordDataResult viaAnotherTrainer = program.RecordHealthData(SessionId, TrainerId, PulseAndWeight, toAnotherTrainer);
        RecordDataResult viaAnotherMember = program.RecordHealthData(SessionId, TrainerId, PulseAndWeight, fromAnotherMember);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(viaAnotherTrainer, Is.EqualTo(RecordDataResult.ConsentNotGiven));
            Assert.That(viaAnotherMember, Is.EqualTo(RecordDataResult.ConsentNotGiven));
            Assert.That(program.Sessions.Single().HealthData, Is.Null);
        });
    }

    [Test]
    public void RecordHealthData_ByAnotherTrainerWithTheirOwnSamtykke_IsRefused()
    {
        // Arrange: only the PT-forløb's trainer writes on its træningspas, even with a Samtykke of their own
        TrainingProgram program = AProgramWithASession();
        var consent = Consent.Give(MemberId, OtherTrainerId, Now);

        // Act
        RecordDataResult result = program.RecordHealthData(SessionId, OtherTrainerId, PulseAndWeight, consent);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(RecordDataResult.NotTheTrainer));
            Assert.That(program.Sessions.Single().HealthData, Is.Null);
        });
    }

    [Test]
    public void TrainingDataOf_AnExerciseWithoutANameOrWithoutSetsOrRepetitionsOrWithANegativeLoad_IsNone()
    {
        // Act and assert
        Assert.Multiple(() =>
        {
            Assert.That(TrainingData.Of([new Exercise(" ", 3, 8, 60m)], notes: null), Is.Null);
            Assert.That(TrainingData.Of([new Exercise("Squat", 0, 8, 60m)], notes: null), Is.Null);
            Assert.That(TrainingData.Of([new Exercise("Squat", 3, 0, 60m)], notes: null), Is.Null);
            Assert.That(TrainingData.Of([new Exercise("Squat", 3, 8, -1m)], notes: null), Is.Null);
        });
    }

    [Test]
    public void TrainingDataOf_NeitherExercisesNorNotes_IsNone()
    {
        // Act and assert
        Assert.That(TrainingData.Of([], notes: "  "), Is.Null);
    }

    [Test]
    public void TrainingDataOf_AnExerciseWithoutLoad_IsTrainingData()
    {
        // Act: a load of 0 is an exercise with the body's own weight
        var data = TrainingData.Of([new Exercise("Armstrækninger", 3, 12, 0m)], notes: null);

        // Assert
        Assert.That(data?.Exercises.Single().Name, Is.EqualTo("Armstrækninger"));
    }

    [Test]
    public void HealthDataOf_NoValueOrAValueThatIsNotPositive_IsNone()
    {
        // Act and assert
        Assert.Multiple(() =>
        {
            Assert.That(HealthData.Of(pulse: null, weight: null), Is.Null);
            Assert.That(HealthData.Of(pulse: 0, weight: null), Is.Null);
            Assert.That(HealthData.Of(pulse: null, weight: -80m), Is.Null);
            Assert.That(HealthData.Of(pulse: 120, weight: null)?.Pulse, Is.EqualTo(120));
        });
    }

    private static TrainingProgram AProgramWithASession()
    {
        var program = TrainingProgram.Start(MemberId, TrainerId, Now);
        program.AddSession(SessionId, TrainerId, Now.AddDays(1));
        return program;
    }
}
