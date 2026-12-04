using MongoDB.Driver;
using TrainingService.Domain;

namespace TrainingService.Repositories;

/// <summary>Stores <see cref="TrainerCalendar"/> in MongoDB's <c>trainerCalendars</c> collection (#1110): one document per personlig træner, found by its id.</summary>
public sealed class TrainerCalendarRepository : ITrainerCalendarRepository
{
    private readonly IMongoCollection<TrainerCalendarDocument> _collection;

    /// <summary>Creates the repository on the service's database.</summary>
    /// <param name="database">The Training database.</param>
    public TrainerCalendarRepository(IMongoDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        _collection = database.GetCollection<TrainerCalendarDocument>("trainerCalendars");
    }

    /// <inheritdoc />
    public async Task<TrainerCalendar?> FindAsync(string personalTrainer, CancellationToken cancellationToken)
    {
        TrainerCalendarDocument? document = await _collection.Find(candidate => candidate.PersonalTrainer == personalTrainer)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (document is null)
        {
            return null;
        }

        return new TrainerCalendar(
            document.PersonalTrainer,
            document.Times.Select(time => new AvailableTime(time.Id, new DateTimeOffset(DateTime.SpecifyKind(time.Start, DateTimeKind.Utc)), time.Duration, time.CenterId, time.PickedBy)))
        {
            Version = document.Version,
        };
    }

    /// <inheritdoc />
    public async Task SaveAsync(TrainerCalendar calendar, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        int version = calendar.Version;
        TrainerCalendarDocument document = Write(calendar, version + 1);
        try
        {
            if (version == 0)
            {
                await _collection.InsertOneAsync(document, cancellationToken: cancellationToken).ConfigureAwait(false);
            }
            else
            {
                ReplaceOneResult result = await _collection.ReplaceOneAsync(
                        candidate => candidate.PersonalTrainer == calendar.PersonalTrainer && candidate.Version == version,
                        document,
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                if (result.MatchedCount == 0)
                {
                    throw new ConcurrencyConflictException($"The calendar of {calendar.PersonalTrainer} was saved by another request since version {version} was read.");
                }
            }
        }
        catch (MongoWriteException exception) when (exception.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            // Another request created the calendar first
            throw new ConcurrencyConflictException($"The calendar of {calendar.PersonalTrainer} was created by another request.", exception);
        }

        calendar.Version = version + 1;
    }

    private static TrainerCalendarDocument Write(TrainerCalendar calendar, int version)
    {
        return new TrainerCalendarDocument
        {
            PersonalTrainer = calendar.PersonalTrainer,
            Version = version,
            Times = [.. calendar.Times.Select(time => new AvailableTimeDocument
            {
                Id = time.Id,
                Start = time.Start.UtcDateTime,
                Duration = time.Duration,
                CenterId = time.CenterId,
                PickedBy = time.PickedBy,
            })],
        };
    }
}
