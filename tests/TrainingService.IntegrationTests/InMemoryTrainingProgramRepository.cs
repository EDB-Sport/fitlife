using System.Collections.Concurrent;
using TrainingService.Domain;
using TrainingService.Repositories;

namespace TrainingService.IntegrationTests;

/// <summary>The PT-forløb in memory, so the endpoint tests need no MongoDB; <c>MongoTrainingProgramRepositoryTests</c> covers the real one.</summary>
internal sealed class InMemoryTrainingProgramRepository : ITrainingProgramRepository
{
    private readonly ConcurrentDictionary<(Guid MemberId, Guid TrainerId), TrainingProgram> _programs = new();

    /// <inheritdoc />
    public Task<TrainingProgram?> FindAsync(Guid memberId, Guid trainerId, CancellationToken cancellationToken)
    {
        _programs.TryGetValue((memberId, trainerId), out TrainingProgram? program);
        return Task.FromResult(program);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<TrainingProgram>> ListForTrainerAsync(Guid trainerId, CancellationToken cancellationToken)
    {
        IReadOnlyList<TrainingProgram> programs = [.. _programs.Values.Where(program => program.TrainerId == trainerId).OrderBy(program => program.StartedAt)];
        return Task.FromResult(programs);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<TrainingProgram>> ListForMemberAsync(Guid memberId, CancellationToken cancellationToken)
    {
        IReadOnlyList<TrainingProgram> programs = [.. _programs.Values.Where(program => program.MemberId == memberId).OrderBy(program => program.StartedAt)];
        return Task.FromResult(programs);
    }

    /// <inheritdoc />
    public Task SaveAsync(TrainingProgram program, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(program);
        _programs[(program.MemberId, program.TrainerId)] = program;
        return Task.CompletedTask;
    }
}
