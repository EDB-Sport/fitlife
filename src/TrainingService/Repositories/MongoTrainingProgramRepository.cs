using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;
using TrainingService.Domain;

namespace TrainingService.Repositories;

/// <summary>
/// The PT-forløb in the <c>trainingPrograms</c> collection (#1331), keyed by member and trainer, so there is one per pair. A
/// save checks the version it read (optimistic concurrency), as the trainer's calendar does.
/// </summary>
/// <param name="database">The service's database.</param>
public sealed class MongoTrainingProgramRepository(IMongoDatabase database) : ITrainingProgramRepository
{
    private readonly IMongoCollection<TrainingProgramDocument> _programs = database.GetCollection<TrainingProgramDocument>("trainingPrograms");

    /// <inheritdoc />
    public async Task<TrainingProgram?> FindAsync(Guid memberId, Guid trainerId, CancellationToken cancellationToken)
    {
        TrainingProgramDocument? document = await _programs.Find(program => program.Id == Key(memberId, trainerId))
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return document?.ToProgram();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TrainingProgram>> ListForTrainerAsync(Guid trainerId, CancellationToken cancellationToken)
    {
        List<TrainingProgramDocument> documents = await _programs.Find(program => program.TrainerId == trainerId)
            .SortBy(program => program.StartedAt)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. documents.Select(document => document.ToProgram())];
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TrainingProgram>> ListForMemberAsync(Guid memberId, CancellationToken cancellationToken)
    {
        List<TrainingProgramDocument> documents = await _programs.Find(program => program.MemberId == memberId)
            .SortBy(program => program.StartedAt)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. documents.Select(document => document.ToProgram())];
    }

    /// <inheritdoc />
    public async Task SaveAsync(TrainingProgram program, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(program);
        int version = program.Version;
        var document = TrainingProgramDocument.From(program, version + 1);
        try
        {
            if (version == 0)
            {
                await _programs.InsertOneAsync(document, cancellationToken: cancellationToken).ConfigureAwait(false);
            }
            else
            {
                ReplaceOneResult result = await _programs.ReplaceOneAsync(
                        stored => stored.Id == document.Id && stored.Version == version,
                        document,
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                if (result.MatchedCount == 0)
                {
                    throw new ConcurrencyConflictException($"The PT-forløb {document.Id} was saved by another request since version {version} was read.");
                }
            }
        }
        catch (MongoWriteException exception) when (exception.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            // Another request started the same PT-forløb first
            throw new ConcurrencyConflictException($"The PT-forløb {document.Id} was started by another request.", exception);
        }

        program.Version = version + 1;
    }

    private static string Key(Guid memberId, Guid trainerId)
    {
        return $"{memberId:N}:{trainerId:N}";
    }

    /// <summary>A PT-forløb as stored: its id is the member and the trainer, the times are BSON dates (UTC).</summary>
    private sealed class TrainingProgramDocument
    {
        [BsonId]
        public string Id { get; init; } = string.Empty;

        [BsonGuidRepresentation(GuidRepresentation.Standard)]
        public Guid MemberId { get; init; }

        [BsonGuidRepresentation(GuidRepresentation.Standard)]
        public Guid TrainerId { get; init; }

        public DateTime StartedAt { get; init; }

        public List<TrainingSessionDocument> Sessions { get; init; } = [];

        public int Version { get; init; }

        public static TrainingProgramDocument From(TrainingProgram program, int version)
        {
            return new TrainingProgramDocument
            {
                Id = Key(program.MemberId, program.TrainerId),
                MemberId = program.MemberId,
                TrainerId = program.TrainerId,
                StartedAt = program.StartedAt.UtcDateTime,
                Sessions = [.. program.Sessions.Select(TrainingSessionDocument.From)],
                Version = version,
            };
        }

        public TrainingProgram ToProgram()
        {
            return TrainingProgram.Restore(
                MemberId,
                TrainerId,
                Utc(StartedAt),
                Sessions.Select(session => session.ToSession()),
                Version);
        }

        internal static DateTimeOffset Utc(DateTime time)
        {
            return new DateTimeOffset(DateTime.SpecifyKind(time, DateTimeKind.Utc));
        }
    }

    /// <summary>A træningspas as stored inside its PT-forløb, with its træningsdata and helbredsdata once written (#1113).</summary>
    private sealed class TrainingSessionDocument
    {
        [BsonGuidRepresentation(GuidRepresentation.Standard)]
        public Guid Id { get; init; }

        public DateTime Start { get; init; }

        [BsonIgnoreIfNull]
        public TrainingDataDocument? TrainingData { get; init; }

        [BsonIgnoreIfNull]
        public HealthDataDocument? HealthData { get; init; }

        public static TrainingSessionDocument From(TrainingSession session)
        {
            TrainingDataDocument? trainingData = null;
            if (session.TrainingData is { } data)
            {
                trainingData = new TrainingDataDocument { Exercises = [.. data.Exercises.Select(ExerciseDocument.From)], Notes = data.Notes };
            }

            HealthDataDocument? healthData = null;
            if (session.HealthData is { } health)
            {
                healthData = new HealthDataDocument { Pulse = health.Pulse, Weight = health.Weight };
            }

            return new TrainingSessionDocument { Id = session.Id, Start = session.Start.UtcDateTime, TrainingData = trainingData, HealthData = healthData };
        }

        public TrainingSession ToSession()
        {
            return new TrainingSession(
                Id,
                TrainingProgramDocument.Utc(Start),
                TrainingData is null ? null : Domain.TrainingData.Of([.. TrainingData.Exercises.Select(exercise => exercise.ToExercise())], TrainingData.Notes),
                HealthData is null ? null : new HealthData(HealthData.Pulse, HealthData.Weight));
        }
    }

    /// <summary>Træningsdata as stored.</summary>
    private sealed class TrainingDataDocument
    {
        public List<ExerciseDocument> Exercises { get; init; } = [];

        [BsonIgnoreIfNull]
        public string? Notes { get; init; }
    }

    /// <summary>One exercise as stored; the load is a BSON decimal, so 62.5 kg stays 62.5.</summary>
    private sealed class ExerciseDocument
    {
        public string Name { get; init; } = string.Empty;

        public int Sets { get; init; }

        public int Repetitions { get; init; }

        [BsonRepresentation(BsonType.Decimal128)]
        public decimal Load { get; init; }

        public static ExerciseDocument From(Exercise exercise)
        {
            return new ExerciseDocument { Name = exercise.Name, Sets = exercise.Sets, Repetitions = exercise.Repetitions, Load = exercise.Load };
        }

        public Exercise ToExercise()
        {
            return new Exercise(Name, Sets, Repetitions, Load);
        }
    }

    /// <summary>Helbredsdata as stored.</summary>
    private sealed class HealthDataDocument
    {
        [BsonIgnoreIfNull]
        public int? Pulse { get; init; }

        [BsonIgnoreIfNull]
        [BsonRepresentation(BsonType.Decimal128)]
        public decimal? Weight { get; init; }
    }
}
