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
                Sessions = [.. program.Sessions.Select(session => new TrainingSessionDocument { Id = session.Id, Start = session.Start.UtcDateTime })],
                Version = version,
            };
        }

        public TrainingProgram ToProgram()
        {
            return TrainingProgram.Restore(
                MemberId,
                TrainerId,
                Utc(StartedAt),
                Sessions.Select(session => new TrainingSession(session.Id, Utc(session.Start))),
                Version);
        }

        private static DateTimeOffset Utc(DateTime time)
        {
            return new DateTimeOffset(DateTime.SpecifyKind(time, DateTimeKind.Utc));
        }
    }

    /// <summary>A træningspas as stored inside its PT-forløb.</summary>
    private sealed class TrainingSessionDocument
    {
        [BsonGuidRepresentation(GuidRepresentation.Standard)]
        public Guid Id { get; init; }

        public DateTime Start { get; init; }
    }
}
