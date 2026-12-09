using TrainingService.Domain;
using TrainingService.Repositories;

namespace TrainingService.IntegrationTests.Repositories;

/// <summary>The PT-forløb in the real MongoDB (#1331): one per member and trainer, with a version check on every save.</summary>
public sealed class MongoTrainingProgramRepositoryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task SaveAsync_AProgramWithATrainingSession_IsFoundAndListedForTheTrainerAndTheMember()
    {
        // Arrange
        var programs = new MongoTrainingProgramRepository(MongoDbFixture.NewDatabase());
        var program = TrainingProgram.Start(Guid.NewGuid(), Guid.NewGuid(), Now);
        await programs.SaveAsync(program, CancellationToken.None).ConfigureAwait(false);
        var sessionId = Guid.NewGuid();
        program.AddSession(sessionId, program.TrainerId, Now.AddDays(3));

        // Act
        await programs.SaveAsync(program, CancellationToken.None).ConfigureAwait(false);
        TrainingProgram? found = await programs.FindAsync(program.MemberId, program.TrainerId, CancellationToken.None).ConfigureAwait(false);
        IReadOnlyList<TrainingProgram> trainers = await programs.ListForTrainerAsync(program.TrainerId, CancellationToken.None).ConfigureAwait(false);
        IReadOnlyList<TrainingProgram> members = await programs.ListForMemberAsync(program.MemberId, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(found?.StartedAt, Is.EqualTo(Now));
            Assert.That(found?.Sessions, Is.EqualTo(new[] { new TrainingSession(sessionId, Now.AddDays(3)) }));
            Assert.That(trainers.Select(stored => stored.MemberId), Is.EqualTo(new[] { program.MemberId }));
            Assert.That(members.Select(stored => stored.TrainerId), Is.EqualTo(new[] { program.TrainerId }));
        });
    }

    [Test]
    public async Task SaveAsync_ATrainingSessionWithItsTrainingDataAndHealthData_IsFoundWithBoth()
    {
        // Arrange (#1113)
        var programs = new MongoTrainingProgramRepository(MongoDbFixture.NewDatabase());
        var program = TrainingProgram.Start(Guid.NewGuid(), Guid.NewGuid(), Now);
        var sessionId = Guid.NewGuid();
        program.AddSession(sessionId, program.TrainerId, Now.AddDays(1));
        TrainingData trainingData = TrainingData.Of([new Exercise("Squat", 3, 8, 62.5m), new Exercise("Armstrækninger", 2, 12, 0m)], "Godt pas")
            ?? throw new InvalidOperationException("Two complete exercises are træningsdata.");
        HealthData healthData = HealthData.Of(pulse: 138, weight: null) ?? throw new InvalidOperationException("A pulse is helbredsdata.");
        program.RecordTrainingData(sessionId, program.TrainerId, trainingData);
        program.RecordHealthData(sessionId, program.TrainerId, healthData, Consent.Give(program.MemberId, program.TrainerId, Now));

        // Act
        await programs.SaveAsync(program, CancellationToken.None).ConfigureAwait(false);
        TrainingProgram found = await Read(programs, program).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(found.Sessions.Single().TrainingData, Is.EqualTo(trainingData));
            Assert.That(found.Sessions.Single().HealthData, Is.EqualTo(healthData));
        });
    }

    [Test]
    public async Task SaveAsync_ASecondNewProgramForTheSameMemberAndTrainer_IsAConflict()
    {
        // Arrange
        var programs = new MongoTrainingProgramRepository(MongoDbFixture.NewDatabase());
        var first = TrainingProgram.Start(Guid.NewGuid(), Guid.NewGuid(), Now);
        await programs.SaveAsync(first, CancellationToken.None).ConfigureAwait(false);
        var second = TrainingProgram.Start(first.MemberId, first.TrainerId, Now.AddMinutes(1));

        // Act and assert
        Assert.ThrowsAsync<ConcurrencyConflictException>(() => programs.SaveAsync(second, CancellationToken.None));
    }

    [Test]
    public async Task SaveAsync_AStaleCopy_IsAConflict()
    {
        // Arrange: two requests read the same PT-forløb, and the first saves
        var programs = new MongoTrainingProgramRepository(MongoDbFixture.NewDatabase());
        var program = TrainingProgram.Start(Guid.NewGuid(), Guid.NewGuid(), Now);
        await programs.SaveAsync(program, CancellationToken.None).ConfigureAwait(false);
        TrainingProgram first = await Read(programs, program).ConfigureAwait(false);
        TrainingProgram stale = await Read(programs, program).ConfigureAwait(false);
        first.AddSession(Guid.NewGuid(), program.TrainerId, Now.AddDays(1));
        await programs.SaveAsync(first, CancellationToken.None).ConfigureAwait(false);
        stale.AddSession(Guid.NewGuid(), program.TrainerId, Now.AddDays(2));

        // Act and assert
        Assert.ThrowsAsync<ConcurrencyConflictException>(() => programs.SaveAsync(stale, CancellationToken.None));
    }

    private static async Task<TrainingProgram> Read(MongoTrainingProgramRepository programs, TrainingProgram program)
    {
        TrainingProgram? found = await programs.FindAsync(program.MemberId, program.TrainerId, CancellationToken.None).ConfigureAwait(false);
        return found ?? throw new InvalidOperationException("The PT-forløb was saved, so it is found.");
    }
}
